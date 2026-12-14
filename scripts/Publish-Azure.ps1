[CmdletBinding()]
param(
    [Parameter(Mandatory=$true)][string]$ServerHost,
    [ValidateRange(1,65535)][int]$ServerPort = 9000,
    [string]$CertificateSha256,
    [string]$StockfishPath,
    [string]$OutputRoot
)

$ErrorActionPreference = 'Stop'
$repo = Split-Path -Parent $PSScriptRoot
if ([Uri]::CheckHostName($ServerHost) -eq [UriHostNameType]::Unknown -or $ServerHost -match '[/\s]') {
    throw 'ServerHost phải là DNS hostname hoặc IP, không kèm giao thức, cổng hay đường dẫn.'
}
if ($CertificateSha256 -and ($CertificateSha256 -notmatch '^[0-9A-Fa-f]{64}$')) {
    throw 'CertificateSha256 phải là fingerprint gồm đúng 64 ký tự hex.'
}
if (-not $OutputRoot) { $OutputRoot = Join-Path $repo 'artifacts\azure' }
$OutputRoot = [IO.Path]::GetFullPath($OutputRoot)
$server = Join-Path $OutputRoot 'server'
$client = Join-Path $OutputRoot 'client'
$serverZip = Join-Path $OutputRoot 'NT106Chess-server-win-x64.zip'
$clientZip = Join-Path $OutputRoot 'NT106Chess-client-win-x64.zip'

if ($StockfishPath -and -not (Test-Path -LiteralPath $StockfishPath -PathType Leaf)) {
    throw "Không tìm thấy Stockfish: $StockfishPath"
}
if (-not (Get-Command dotnet -ErrorAction SilentlyContinue)) { throw 'Cần cài .NET 10 SDK để publish.' }

New-Item -ItemType Directory -Force -Path $OutputRoot | Out-Null
foreach ($path in @($server, $client, $serverZip, $clientZip)) {
    if (Test-Path -LiteralPath $path) { Remove-Item -LiteralPath $path -Recurse -Force }
}
Push-Location $repo
try {
    & dotnet publish ChessSever -c Release -r win-x64 --self-contained true `
        -p:DebugType=None -p:DebugSymbols=false -o $server --nologo
    if ($LASTEXITCODE -ne 0) { throw 'Publish ChessSever thất bại.' }
    # SkiaSharp includes native debugging symbols even when managed symbols are disabled.
    Get-ChildItem -LiteralPath $server -Filter '*.pdb' -File -Recurse | Remove-Item -Force
    & dotnet publish ChessClient -c Release -r win-x64 --self-contained true `
        -p:DebugType=None -p:DebugSymbols=false -o $client --nologo
    if ($LASTEXITCODE -ne 0) { throw 'Publish ChessClient thất bại.' }
    foreach ($file in @('ChessClient.exe','ChessClient.dll','ChessGameLogic.dll','Shared.dll','coreclr.dll')) {
        if (!(Test-Path -LiteralPath (Join-Path $client $file) -PathType Leaf)) { throw "Gói client thiếu $file" }
    }

    New-Item -ItemType Directory -Force -Path (Join-Path $server 'DataBase') | Out-Null
    Copy-Item (Join-Path $repo 'DataBase\MainDataBase.sql') (Join-Path $server 'DataBase\MainDataBase.sql')
    Copy-Item (Join-Path $PSScriptRoot 'Install-Azure-Server.ps1') $server
    Copy-Item (Join-Path $PSScriptRoot 'Install-Stockfish.ps1') $server
    Copy-Item (Join-Path $PSScriptRoot 'Enable-ChatModeration.ps1') $server
    if ($StockfishPath) {
        $engineDirectory = Join-Path $server 'Stockfish'
        New-Item -ItemType Directory -Force -Path $engineDirectory | Out-Null
        Copy-Item -LiteralPath $StockfishPath -Destination (Join-Path $engineDirectory 'stockfish.exe')
        $engine = 'C:\ProgramData\NT106Chess\stockfish.exe'
    } else { $engine = '' }

    $config = [ordered]@{
        CHESS_BIND = '0.0.0.0'
        CHESS_PORT = [string]$ServerPort
        CHESS_TLS_PFX = 'server.pfx'
        CHESS_TLS_PASSWORD = 'SET-PFX-PASSWORD-BEFORE-INSTALL'
        CHESS_SQL_INSTANCE = '.\SQLEXPRESS'
        CHESS_SQL_CONNECTION = 'Server=.\SQLEXPRESS;Database=OnlineChessDB;Integrated Security=True;Encrypt=True;TrustServerCertificate=True'
        CHESS_DATA_DIR = 'C:\ProgramData\NT106Chess\Data'
        CHESS_STOCKFISH_PATH = $engine
        CHESS_SMTP_HOST = ''
        CHESS_SMTP_PORT = '587'
        CHESS_SMTP_SECURITY = 'StartTls'
        CHESS_SMTP_FROM = ''
        CHESS_SMTP_USER = ''
        CHESS_SMTP_PASSWORD = ''
    }
    $json = $config | ConvertTo-Json
    [IO.File]::WriteAllText((Join-Path $server 'hosting.example.json'), $json, [Text.UTF8Encoding]::new($false))
    $clientConfig = [ordered]@{ host = $ServerHost; port = $ServerPort }
    if ($CertificateSha256) { $clientConfig.certificateSha256 = $CertificateSha256.ToUpperInvariant() }
    [IO.File]::WriteAllText((Join-Path $client 'server.json'), ($clientConfig | ConvertTo-Json), [Text.UTF8Encoding]::new($false))

    Copy-Item (Join-Path $PSScriptRoot 'New-Azure-TlsCertificate.ps1') $server
    Compress-Archive -Path (Join-Path $server '*') -DestinationPath $serverZip -CompressionLevel Optimal
    Compress-Archive -Path (Join-Path $client '*') -DestinationPath $clientZip -CompressionLevel Optimal
    foreach ($zip in @($serverZip, $clientZip)) {
        $hash = (Get-FileHash -LiteralPath $zip -Algorithm SHA256).Hash.ToLowerInvariant()
        [IO.File]::WriteAllText("$zip.sha256", "$hash  $(Split-Path -Leaf $zip)`n", [Text.UTF8Encoding]::new($false))
    }
    Write-Host "Server package: $serverZip"
    Write-Host "Client package: $clientZip"
    Write-Host "Configured client hostname: $ServerHost`:$ServerPort"
    if (-not $CertificateSha256) { Write-Warning 'No certificate pin included. The client will require a TLS certificate trusted by Windows and matching the server hostname.' }
} finally { Pop-Location }
