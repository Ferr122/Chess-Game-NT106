[CmdletBinding()]
param(
    [Parameter(Mandatory=$true)][string]$ConfigPath,
    [string]$InstallRoot = 'C:\Chess\Server',
    [string]$DataRoot = 'C:\ProgramData\NT106Chess'
)

$ErrorActionPreference = 'Stop'
$identity = [Security.Principal.WindowsIdentity]::GetCurrent()
$principal = [Security.Principal.WindowsPrincipal]::new($identity)
if (-not $principal.IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)) {
    throw 'Mở PowerShell bằng Run as administrator rồi chạy lại.'
}
$payload = Split-Path -Parent $MyInvocation.MyCommand.Path
$configSource = [IO.Path]::GetFullPath($ConfigPath)
$config = Get-Content -LiteralPath $configSource -Raw | ConvertFrom-Json
foreach ($key in @('CHESS_BIND','CHESS_PORT','CHESS_TLS_PFX','CHESS_TLS_PASSWORD','CHESS_SQL_CONNECTION')) {
    if ([string]::IsNullOrWhiteSpace([string]$config.$key)) { throw "Thiếu $key trong hosting.json." }
}
if ($config.CHESS_BIND -ne '0.0.0.0') { throw 'Azure public VM cần CHESS_BIND=0.0.0.0.' }
if ([int]$config.CHESS_PORT -lt 1 -or [int]$config.CHESS_PORT -gt 65535) { throw 'Cổng máy chủ phải nằm trong khoảng 1 đến 65535.' }
$pfxPath = [string]$config.CHESS_TLS_PFX
if (-not [IO.Path]::IsPathRooted($pfxPath)) { $pfxPath = Join-Path (Split-Path -Parent $configSource) $pfxPath }
$pfxPath = [IO.Path]::GetFullPath($pfxPath)
if (-not (Test-Path -LiteralPath $pfxPath -PathType Leaf)) { throw "Không tìm thấy TLS PFX: $pfxPath" }
$securePassword = ConvertTo-SecureString ([string]$config.CHESS_TLS_PASSWORD) -AsPlainText -Force
$pfx = Get-PfxData -FilePath $pfxPath -Password $securePassword
if (-not $pfx.EndEntityCertificates) { throw 'PFX không chứa chứng chỉ server.' }
$certificate = $pfx.EndEntityCertificates[0]
if ($certificate.NotAfter -le [DateTime]::Now -or $certificate.NotBefore -gt [DateTime]::Now) { throw 'Chứng chỉ TLS đã hết hạn hoặc chưa có hiệu lực.' }
if (-not (Get-Command sqlcmd -ErrorAction SilentlyContinue)) {
    throw 'Cài SQL Server Express instance SQLEXPRESS và sqlcmd, rồi chạy lại script.'
}
$sqlInstance = if ($config.CHESS_SQL_INSTANCE) { [string]$config.CHESS_SQL_INSTANCE } else { '.\SQLEXPRESS' }
New-Item -ItemType Directory -Force -Path $InstallRoot, $DataRoot | Out-Null
$acl = Get-Acl -LiteralPath $DataRoot
$acl.SetAccessRuleProtection($true, $false)
foreach ($name in @('SYSTEM','BUILTIN\Administrators')) {
    $rule = [Security.AccessControl.FileSystemAccessRule]::new($name,'FullControl','ContainerInherit,ObjectInherit','None','Allow')
    $acl.SetAccessRule($rule)
}
$serviceRule = [Security.AccessControl.FileSystemAccessRule]::new('NT AUTHORITY\NETWORK SERVICE','Modify',
    'ContainerInherit,ObjectInherit','None','Allow')
$acl.SetAccessRule($serviceRule)
Set-Acl -LiteralPath $DataRoot -AclObject $acl
if (-not (Test-Path (Join-Path $payload 'ChessSever.exe') -PathType Leaf)) {
    throw 'Extract server ZIP beside Install-Azure-Server.ps1, then run the script from the extracted folder.'
}
$serviceName = 'NT106Chess'
$service = Get-Service -Name $serviceName -ErrorAction SilentlyContinue
$engineSource = Join-Path $payload 'Stockfish\stockfish.exe'
if ($config.CHESS_STOCKFISH_PATH -and !(Test-Path -LiteralPath $engineSource -PathType Leaf) -and
    !(Test-Path -LiteralPath $config.CHESS_STOCKFISH_PATH -PathType Leaf)) {
    throw 'Không tìm thấy Stockfish trong gói server hoặc theo đường dẫn trong hosting.json.'
}
if ($service -and $service.Status -ne 'Stopped') {
    Stop-Service -Name $serviceName -Force
    $service.WaitForStatus('Stopped',[TimeSpan]::FromSeconds(30))
}
Get-ChildItem -LiteralPath $payload | Where-Object { $_.Name -ne 'hosting.json' -and $_.Extension -notin '.pfx','.p12' } |
    Copy-Item -Destination $InstallRoot -Recurse -Force
$tlsDestination = Join-Path $DataRoot 'server.pfx'
if ($pfxPath -ne $tlsDestination) { Copy-Item -LiteralPath $pfxPath -Destination $tlsDestination -Force }
if ($config.CHESS_STOCKFISH_PATH -and (Test-Path -LiteralPath $engineSource -PathType Leaf)) {
    Copy-Item -LiteralPath $engineSource -Destination (Join-Path $DataRoot 'stockfish.exe') -Force
    $config.CHESS_STOCKFISH_PATH = Join-Path $DataRoot 'stockfish.exe'
}
$config.CHESS_TLS_PFX = $tlsDestination
$config.CHESS_DATA_DIR = Join-Path $DataRoot 'Data'
$config.CHESS_SQL_INSTANCE = $sqlInstance
$config.CHESS_SQL_CONNECTION = ([string]$config.CHESS_SQL_CONNECTION).Replace('.\SQLEXPRESS', $sqlInstance)
$configDestination = Join-Path $DataRoot 'hosting.json'
$config | ConvertTo-Json | Set-Content -LiteralPath $configDestination -Encoding UTF8

$installAcl = Get-Acl -LiteralPath $InstallRoot
$installRule = [Security.AccessControl.FileSystemAccessRule]::new('NT AUTHORITY\NETWORK SERVICE','ReadAndExecute',
    'ContainerInherit,ObjectInherit','None','Allow')
$installAcl.SetAccessRule($installRule)
Set-Acl -LiteralPath $InstallRoot -AclObject $installAcl

$database = Join-Path $InstallRoot 'DataBase\MainDataBase.sql'
& sqlcmd -S $sqlInstance -E -C -b -f 65001 -i $database
if ($LASTEXITCODE -ne 0) { throw 'Khởi tạo SQL Server thất bại. Kiểm tra instance SQL Server và quyền Administrator.' }
$serviceLogin = @"
IF SUSER_ID(N'NT AUTHORITY\NETWORK SERVICE') IS NULL
    CREATE LOGIN [NT AUTHORITY\NETWORK SERVICE] FROM WINDOWS;
USE OnlineChessDB;
IF USER_ID(N'NT AUTHORITY\NETWORK SERVICE') IS NULL
    CREATE USER [NT AUTHORITY\NETWORK SERVICE] FOR LOGIN [NT AUTHORITY\NETWORK SERVICE];
ALTER ROLE [db_owner] ADD MEMBER [NT AUTHORITY\NETWORK SERVICE];
"@
& sqlcmd -S $sqlInstance -E -C -b -Q $serviceLogin
if ($LASTEXITCODE -ne 0) { throw 'Không cấp quyền truy cập OnlineChessDB cho dịch vụ.' }

$port = [int]$config.CHESS_PORT
Get-NetFirewallRule -DisplayName 'NT106 Chess Server TCP' -ErrorAction SilentlyContinue | Remove-NetFirewallRule
New-NetFirewallRule -DisplayName 'NT106 Chess Server TCP' -Direction Inbound -Action Allow `
    -Protocol TCP -LocalPort $port -Profile Domain,Private,Public | Out-Null

$binary = Join-Path $InstallRoot 'ChessSever.exe'
$arguments = '"{0}" --service --config "{1}"' -f $binary, $configDestination
if (-not $service) {
    New-Service -Name $serviceName -DisplayName 'NT106 Chess Game Server' -Description 'TCP/TLS server for Online Chess NT106' `
        -BinaryPathName $arguments -StartupType Automatic | Out-Null
}
# Windows PowerShell 5.1 and legacy argument passing strip embedded quotes.
$scBinaryPath = $arguments
if (-not $PSNativeCommandArgumentPassing -or $PSNativeCommandArgumentPassing -eq 'Legacy') {
    $scBinaryPath = $arguments.Replace('"', '\"')
}
& sc.exe config $serviceName binPath= $scBinaryPath obj= 'NT AUTHORITY\NetworkService' start= delayed-auto
if ($LASTEXITCODE -ne 0) { throw "Không cấu hình được dịch vụ Windows (sc.exe config, mã $LASTEXITCODE)." }
& sc.exe failure $serviceName reset= 86400 actions= restart/5000/restart/30000/restart/60000
if ($LASTEXITCODE -ne 0) { throw "Không cấu hình được tự khởi động lại dịch vụ (sc.exe failure, mã $LASTEXITCODE)." }
Start-Service -Name $serviceName
(Get-Service -Name $serviceName).WaitForStatus('Running',[TimeSpan]::FromSeconds(45))
Write-Host 'NT106Chess service is running; startup type is Automatic.' -ForegroundColor Green
Write-Host "Check logs: $DataRoot\Logs\server.log"
Write-Host "Allow TCP $port in the Azure Network Security Group before connecting."
Write-Host 'Expose TCP 1433 only if an external database is intentionally used; never expose the PFX.'
