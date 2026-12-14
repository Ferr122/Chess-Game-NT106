[CmdletBinding()]
param(
    [Parameter(Mandatory=$true)][System.Net.IPAddress]$PublicIp,
    [ValidateRange(30,397)][int]$ValidDays = 365,
    [string]$OutputPath = (Join-Path $PWD 'server.pfx')
)

$ErrorActionPreference = 'Stop'
$rsa = [Security.Cryptography.RSA]::Create(3072)
$request = [Security.Cryptography.X509Certificates.CertificateRequest]::new(
    "CN=$PublicIp", $rsa, [Security.Cryptography.HashAlgorithmName]::SHA256,
    [Security.Cryptography.RSASignaturePadding]::Pkcs1)
$san = [Security.Cryptography.X509Certificates.SubjectAlternativeNameBuilder]::new()
$san.AddIpAddress($PublicIp)
$request.CertificateExtensions.Add($san.Build($true))
$request.CertificateExtensions.Add([Security.Cryptography.X509Certificates.X509BasicConstraintsExtension]::new($false,$false,0,$true))
$request.CertificateExtensions.Add([Security.Cryptography.X509Certificates.X509KeyUsageExtension]::new(
    [Security.Cryptography.X509Certificates.X509KeyUsageFlags]::DigitalSignature -bor
    [Security.Cryptography.X509Certificates.X509KeyUsageFlags]::KeyEncipherment,$true))
$eku = [Security.Cryptography.OidCollection]::new()
[void]$eku.Add([Security.Cryptography.Oid]::new('1.3.6.1.5.5.7.3.1','Server Authentication'))
$request.CertificateExtensions.Add([Security.Cryptography.X509Certificates.X509EnhancedKeyUsageExtension]::new($eku,$true))
$notBefore = [DateTimeOffset]::UtcNow.AddMinutes(-5)
$certificate = $request.CreateSelfSigned($notBefore,$notBefore.AddDays($ValidDays))
$random = [byte[]]::new(36)
$generator = [Security.Cryptography.RandomNumberGenerator]::Create()
try { $generator.GetBytes($random) } finally { $generator.Dispose() }
$password = [Convert]::ToBase64String($random)
$fullPath = [IO.Path]::GetFullPath($OutputPath)
New-Item -ItemType Directory -Force -Path (Split-Path -Parent $fullPath) | Out-Null
$pfxBytes = $certificate.Export([Security.Cryptography.X509Certificates.X509ContentType]::Pfx,$password)
[IO.File]::WriteAllBytes($fullPath,$pfxBytes)
$sha = [Security.Cryptography.SHA256]::Create()
try { $fingerprint = -join ($sha.ComputeHash($certificate.RawData) | ForEach-Object { $_.ToString('X2') }) }
finally { $sha.Dispose(); $certificate.Dispose(); $rsa.Dispose() }
Write-Host "Created PFX for IP SAN $PublicIp at $fullPath"
Write-Host "Valid until $($notBefore.AddDays($ValidDays).ToLocalTime().ToString('yyyy-MM-dd'))"
Write-Host "SHA-256: $fingerprint"
Write-Host 'PFX password (copy to the protected hosting.json, then close/clear this terminal):'
Write-Host $password
