<#
    Creates a self-signed code signing certificate for local builds and marks it
    trusted for the current user.

    Why: a freshly compiled, unsigned executable that copies itself into the
    user profile and registers for autostart is the exact shape Defender's
    machine learning model calls a dropper (Trojan:Win32/Bearfoos.A!ml). A
    signature does not buy cloud reputation, but it does stop Windows calling
    the app an unknown publisher and it lowers the heuristic score.

    Everything lands in the CurrentUser stores, so no administrator rights are
    needed and nothing changes for other accounts on this machine.

    To undo: .\build\new-signing-cert.ps1 -Remove
#>
[CmdletBinding()]
param(
    [string]$Subject = 'CN=Denis Matakov',
    [int]$Years = 10,
    [switch]$Remove
)

$ErrorActionPreference = 'Stop'

function Get-LocalSigningCert {
    param([string]$Subject)
    Get-ChildItem Cert:\CurrentUser\My -CodeSigningCert -ErrorAction SilentlyContinue |
        Where-Object { $_.Subject -eq $Subject } |
        Sort-Object NotAfter -Descending |
        Select-Object -First 1
}

if ($Remove) {
    $removed = 0
    foreach ($store in 'My', 'Root', 'TrustedPublisher') {
        Get-ChildItem "Cert:\CurrentUser\$store" -ErrorAction SilentlyContinue |
            Where-Object { $_.Subject -eq $Subject -and $_.Issuer -eq $Subject } |
            ForEach-Object {
                Remove-Item $_.PSPath -Force
                Write-Host "removed from CurrentUser\$store : $($_.Thumbprint)" -ForegroundColor DarkGray
                $removed++
            }
    }
    if ($removed -eq 0) { Write-Host "Nothing to remove for $Subject." -ForegroundColor Yellow }
    else { Write-Host "Removed $removed certificate entries." -ForegroundColor Green }
    return
}

$cert = Get-LocalSigningCert -Subject $Subject
if ($cert) {
    Write-Host "Reusing existing certificate $($cert.Thumbprint) (valid until $($cert.NotAfter))" -ForegroundColor DarkGray
} else {
    $cert = New-SelfSignedCertificate `
        -Type CodeSigningCert `
        -Subject $Subject `
        -FriendlyName 'Fast Audio Switch local build signing' `
        -CertStoreLocation Cert:\CurrentUser\My `
        -KeyUsage DigitalSignature `
        -KeyAlgorithm RSA `
        -KeyLength 3072 `
        -HashAlgorithm SHA256 `
        -KeyExportPolicy Exportable `
        -NotAfter (Get-Date).AddYears($Years)
    Write-Host "Created certificate $($cert.Thumbprint)" -ForegroundColor Green
}

# A signature only counts as trusted once the (self-signed) issuer is trusted.
# Windows shows a confirmation dialog the first time something is added to the
# user's Root store - that prompt is expected and has to be accepted.
$publicOnly = [System.Security.Cryptography.X509Certificates.X509Certificate2]::new($cert.RawData)

foreach ($storeName in 'Root', 'TrustedPublisher') {
    $store = [System.Security.Cryptography.X509Certificates.X509Store]::new(
        $storeName, [System.Security.Cryptography.X509Certificates.StoreLocation]::CurrentUser)
    $store.Open('ReadWrite')
    try {
        $already = $store.Certificates | Where-Object { $_.Thumbprint -eq $cert.Thumbprint }
        if ($already) {
            Write-Host "already trusted in CurrentUser\$storeName" -ForegroundColor DarkGray
        } else {
            $store.Add($publicOnly)
            Write-Host "added to CurrentUser\$storeName" -ForegroundColor Green
        }
    } finally {
        $store.Close()
    }
}

Write-Host ''
Write-Host "Thumbprint : $($cert.Thumbprint)"
Write-Host "Subject    : $($cert.Subject)"
Write-Host "Valid until: $($cert.NotAfter)"
Write-Host 'build.ps1 now signs every build with this certificate.' -ForegroundColor Green
