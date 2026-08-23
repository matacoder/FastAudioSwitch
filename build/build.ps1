<#
    Builds FastAudioSwitch.exe.

    Targets .NET Framework 4.8, which ships with Windows 10 and 11, so the
    result is one self-contained ~150 KB executable with nothing to install.
    Compiles with whichever C# compiler is on the machine: the Roslyn compiler
    from a .NET SDK if there is one, otherwise the in-box csc.exe.
#>
[CmdletBinding()]
param(
    [string]$Configuration = 'Release',
    [switch]$Run,
    [switch]$NoSign,
    [string]$CertSubject = 'CN=Denis Matakov'
)

$ErrorActionPreference = 'Stop'

$root    = Split-Path -Parent $PSScriptRoot
$srcDir  = Join-Path $root 'src'
$outDir  = Join-Path $root 'build\out'
$exePath = Join-Path $outDir 'FastAudioSwitch.exe'
$iconPath = Join-Path $root 'assets\app.ico'
$manifest = Join-Path $srcDir 'app.manifest'

$framework = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319'
if (-not (Test-Path $framework)) {
    $framework = Join-Path $env:WINDIR 'Microsoft.NET\Framework\v4.0.30319'
}
if (-not (Test-Path $framework)) {
    throw '.NET Framework 4.x was not found. Windows 10/11 ships with it; on older systems install .NET Framework 4.8.'
}

$references = @(
    'mscorlib.dll'
    'System.dll'
    'System.Core.dll'
    'System.Drawing.dll'
    'System.Windows.Forms.dll'
) | ForEach-Object { Join-Path $framework $_ }

New-Item -ItemType Directory -Force -Path $outDir | Out-Null

$sources = Get-ChildItem -Path $srcDir -Filter *.cs -File | ForEach-Object { $_.FullName }
if ($sources.Count -eq 0) { throw "No .cs files found in $srcDir" }

$cscArgs = @(
    '-noconfig'
    '-nostdlib+'
    '-nologo'
    '-target:winexe'
    '-platform:anycpu'
    '-langversion:7.3'
    '-codepage:65001'
    '-warnaserror-'
    "-out:$exePath"
    "-win32manifest:$manifest"
)
if ($Configuration -eq 'Release') {
    $cscArgs += @('-optimize+', '-debug-')
} else {
    $cscArgs += @('-optimize-', '-debug+')
}
if (Test-Path $iconPath) {
    $cscArgs += "-win32icon:$iconPath"
}
$cscArgs += ($references | ForEach-Object { "-r:$_" })
$cscArgs += $sources

# Prefer the Roslyn compiler from a .NET SDK: the in-box csc.exe only speaks C# 5.
$roslyn = Get-ChildItem -Path (Join-Path $env:ProgramFiles 'dotnet\sdk') -Filter 'csc.dll' `
              -Recurse -ErrorAction SilentlyContinue |
          Where-Object { $_.FullName -like '*Roslyn\bincore\csc.dll' } |
          Sort-Object FullName -Descending |
          Select-Object -First 1

if ($roslyn) {
    Write-Host "Compiling with Roslyn ($($roslyn.FullName))" -ForegroundColor DarkGray
    & dotnet exec $roslyn.FullName @cscArgs
} else {
    $csc = Join-Path $framework 'csc.exe'
    if (-not (Test-Path $csc)) { throw "No C# compiler found (looked for a .NET SDK and $csc)." }
    Write-Host "Compiling with $csc" -ForegroundColor DarkGray
    & $csc @cscArgs
}

if ($LASTEXITCODE -ne 0) { throw "Compilation failed with exit code $LASTEXITCODE." }

$size = [math]::Round((Get-Item $exePath).Length / 1KB, 1)
Write-Host "Built $exePath ($size KB)" -ForegroundColor Green

# Sign when a local code signing certificate exists. Run new-signing-cert.ps1
# once to create one; without it the build simply stays unsigned.
if (-not $NoSign) {
    $cert = Get-ChildItem Cert:\CurrentUser\My -CodeSigningCert -ErrorAction SilentlyContinue |
                Where-Object { $_.Subject -eq $CertSubject -and $_.NotAfter -gt (Get-Date) } |
                Sort-Object NotAfter -Descending |
                Select-Object -First 1

    if (-not $cert) {
        Write-Host "Not signed: no code signing certificate for $CertSubject." -ForegroundColor Yellow
        Write-Host "            Run build\new-signing-cert.ps1 to create one." -ForegroundColor Yellow
    } else {
        # A timestamp keeps the signature valid past the certificate's expiry,
        # but it needs the network, so a failure there is not fatal.
        $signed = $null
        foreach ($ts in 'http://timestamp.digicert.com', $null) {
            try {
                $signed = if ($ts) {
                    Set-AuthenticodeSignature -FilePath $exePath -Certificate $cert `
                        -HashAlgorithm SHA256 -TimestampServer $ts -ErrorAction Stop
                } else {
                    Set-AuthenticodeSignature -FilePath $exePath -Certificate $cert `
                        -HashAlgorithm SHA256 -ErrorAction Stop
                }
                if ($signed.Status -eq 'Valid') { break }
            } catch {
                Write-Host "  timestamping failed, retrying without it" -ForegroundColor DarkGray
            }
        }

        if ($signed -and $signed.Status -eq 'Valid') {
            $stamped = if ($signed.TimeStamperCertificate) { ', timestamped' } else { '' }
            Write-Host "Signed by $($cert.Subject)$stamped" -ForegroundColor Green
        } else {
            Write-Host "Signing failed: $($signed.Status) $($signed.StatusMessage)" -ForegroundColor Yellow
        }
    }
}

if ($Run) {
    Start-Process -FilePath $exePath
}
