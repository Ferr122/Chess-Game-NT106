[CmdletBinding()]
param(
    # Use this mode to prepare the engine without touching a service.
    [ValidateNotNullOrEmpty()][string]$PackageDirectory,
    [string]$ArchivePath
)

$ErrorActionPreference = 'Stop'
$dataRoot = 'C:\ProgramData\NT106Chess'
$configFile = Join-Path $dataRoot 'hosting.json'
if (!$PackageDirectory) {
    $service = Get-Service NT106Chess
    $config = Get-Content -LiteralPath $configFile -Raw -Encoding UTF8 | ConvertFrom-Json
    $PackageDirectory = Join-Path $dataRoot 'Stockfish-19'
    if ($config.CHESS_STOCKFISH_PATH -eq (Join-Path $PackageDirectory 'stockfish.exe') -and
        (Test-Path -LiteralPath $config.CHESS_STOCKFISH_PATH -PathType Leaf)) {
        Write-Output 'Stockfish 19 already configured.'
        return
    }
}

# Official universal x64 build, including the license and corresponding sources.
$url = 'https://github.com/official-stockfish/Stockfish/releases/download/sf_19/stockfish-windows-x86-64-universal.zip'
$digest = '3C8BF1F9EA66A09350A40DF4F632288285AC206D99F33AB5842C408FC30B48A7'
$temp = Join-Path $env:TEMP ('nt106-sf-' + [guid]::NewGuid())
New-Item -ItemType Directory -Path $temp | Out-Null
try {
    if (!$ArchivePath) {
        $ArchivePath = Join-Path $temp 'stockfish.zip'
        $ProgressPreference = 'SilentlyContinue'
        Invoke-WebRequest -Uri $url -OutFile $ArchivePath -UseBasicParsing
    }
    if ((Get-FileHash -LiteralPath $ArchivePath -Algorithm SHA256).Hash -ne $digest) {
        throw 'Stockfish archive SHA-256 mismatch.'
    }
    Expand-Archive -LiteralPath $ArchivePath -DestinationPath $temp
    $folder = Join-Path $temp 'stockfish'
    Rename-Item -LiteralPath (Join-Path $folder 'stockfish-windows-x86-64-universal.exe') -NewName 'stockfish.exe'
    $output = @('uci','isready','quit') | & (Join-Path $folder 'stockfish.exe')
    if ($LASTEXITCODE -ne 0 -or $output -notcontains 'readyok') { throw 'Stockfish UCI check failed.' }
    New-Item -ItemType Directory -Path $PackageDirectory -Force | Out-Null
    Copy-Item -Path (Join-Path $folder '*') -Destination $PackageDirectory -Recurse -Force
} finally {
    Remove-Item -LiteralPath $temp -Recurse -Force
}
if ($PSBoundParameters.ContainsKey('PackageDirectory')) { return }

$config = Get-Content -LiteralPath $configFile -Raw -Encoding UTF8 | ConvertFrom-Json
$config | Add-Member -Force -NotePropertyName CHESS_STOCKFISH_PATH -NotePropertyValue (Join-Path $PackageDirectory 'stockfish.exe')
if (Get-NetTCPConnection | Where-Object { $_.State -eq 'Established' -and $_.LocalPort -eq [int]$config.CHESS_PORT }) {
    throw 'Players connected. Engine staged. Retry installation when idle.'
}
$backup = Join-Path $dataRoot ('hosting-' + [guid]::NewGuid() + '.bak')
Copy-Item -LiteralPath $configFile -Destination $backup
try {
    $config | ConvertTo-Json | Set-Content -LiteralPath $configFile -Encoding UTF8
    if ($service.Status -eq 'Running') {
        Restart-Service NT106Chess -ErrorAction Stop
        (Get-Service NT106Chess).WaitForStatus('Running', [TimeSpan]::FromSeconds(45))
    }
} catch {
    Copy-Item -LiteralPath $backup -Destination $configFile -Force
    if ($service.Status -eq 'Running') { Start-Service NT106Chess }
    throw
}
Remove-Item -LiteralPath $backup -Force
Get-Content (Join-Path $dataRoot 'Logs\server.log') -Tail 20 | Select-String 'Stockfish=' | Select-Object -Last 1 -ExpandProperty Line
Write-Output "NT106Chess=$((Get-Service NT106Chess).Status)"
