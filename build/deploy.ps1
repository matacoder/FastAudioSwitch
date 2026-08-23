<#
    Puts the built executable in a permanent folder and registers its shortcuts.

    Deployment is deliberately a separate step performed by this script (or by
    you, in Explorer) rather than by the application itself. An .exe that copies
    its own image into the user profile and then registers for startup is the
    behavioural signature of a dropper, and Windows Defender quarantines it as
    one - it did exactly that to earlier builds. Copying a file with a script is
    an ordinary thing to do; the app stays innocent.

    Usage:
        .\build\deploy.ps1                       # to %LOCALAPPDATA%\Programs\FastAudioSwitch
        .\build\deploy.ps1 -Destination C:\Tools\FastAudioSwitch
        .\build\deploy.ps1 -NoShortcuts          # copy only
        .\build\deploy.ps1 -Remove               # take the shortcuts back and delete the folder
#>
[CmdletBinding()]
param(
    [string]$Destination = (Join-Path $env:LOCALAPPDATA 'Programs\FastAudioSwitch'),
    [switch]$NoShortcuts,
    [switch]$Remove
)

$ErrorActionPreference = 'Stop'

$root       = Split-Path -Parent $PSScriptRoot
$sourceExe  = Join-Path $root 'build\out\FastAudioSwitch.exe'
$sourceIni  = Join-Path $root 'build\out\FastAudioSwitch.ini'
$targetExe  = Join-Path $Destination 'FastAudioSwitch.exe'
$targetIni  = Join-Path $Destination 'FastAudioSwitch.ini'

function Stop-RunningCopies {
    Get-Process FastAudioSwitch -ErrorAction SilentlyContinue | ForEach-Object {
        $_ | Stop-Process -Force
    }
    Start-Sleep -Milliseconds 400
}

if ($Remove) {
    if (Test-Path $targetExe) {
        & $targetExe --unregister | Out-Null
    }
    Stop-RunningCopies
    if (Test-Path $Destination) {
        Remove-Item $Destination -Recurse -Force
        Write-Host "Removed $Destination" -ForegroundColor Green
    } else {
        Write-Host "Nothing at $Destination" -ForegroundColor Yellow
    }
    return
}

if (-not (Test-Path $sourceExe)) { throw "Build first: $sourceExe does not exist." }

$signature = Get-AuthenticodeSignature $sourceExe
if ($signature.Status -ne 'Valid') {
    Write-Host "Warning: the build is not validly signed ($($signature.Status))." -ForegroundColor Yellow
}

Stop-RunningCopies
New-Item -ItemType Directory -Force -Path $Destination | Out-Null
Copy-Item $sourceExe $targetExe -Force

# Settings travel with the app, but never overwrite what is already there.
if ((Test-Path $sourceIni) -and -not (Test-Path $targetIni)) {
    Copy-Item $sourceIni $targetIni
    Write-Host "Copied settings alongside the executable" -ForegroundColor DarkGray
}

Write-Host "Deployed to $targetExe" -ForegroundColor Green

if (-not $NoShortcuts) {
    & $targetExe --register | Out-Null
    if ($LASTEXITCODE -eq 0) {
        Write-Host 'Registered Start menu and autostart shortcuts' -ForegroundColor Green
    } else {
        Write-Host "Shortcut registration returned $LASTEXITCODE" -ForegroundColor Yellow
    }
}

Start-Process $targetExe
Write-Host 'Started.' -ForegroundColor Green
