#Requires -RunAsAdministrator
[CmdletBinding()]
param()

$ErrorActionPreference = 'Stop'
$root = 'C:\ProgramData\NT106Chess'
$path = Join-Path $root 'hosting.json'
$log = Join-Path $root 'Logs\server.log'
if ((Get-Service NT106Chess).Status -ne 'Running') { throw 'Start NT106Chess before configuring moderation.' }
if (!(Select-String -LiteralPath $log -SimpleMatch ' Moderation=' -Quiet)) {
    throw 'Install the server build with separate chat moderation support first.'
}

function Enable-ChatModeration {
    $secure = Read-Host 'OpenAI API key for chat moderation (hidden)' -AsSecureString
    try {
        $key = [System.Net.NetworkCredential]::new('', $secure).Password.Trim()
        if (!$key -or $key -match '\s') { throw 'Enter a valid OpenAI API key.' }
        $body = @{ model = 'omni-moderation-latest'; input = 'Good game!' } | ConvertTo-Json
        try {
            $response = Invoke-RestMethod -Method Post -Uri 'https://api.openai.com/v1/moderations' `
                -Headers @{ Authorization = "Bearer $key" } -ContentType 'application/json' `
                -Body $body -TimeoutSec 15 -MaximumRedirection 0 -ErrorAction Stop
        } catch {
            $status = [int]$_.Exception.Response.StatusCode
            throw "Moderation check failed (HTTP $status). Check network, API key and /v1/moderations permissions. No changes saved."
        }
        if ($response.results[0].flagged -ne $false -or !$response.results[0].categories) {
            throw 'Unexpected moderation result. No changes saved.'
        }
        $config = Get-Content -LiteralPath $path -Raw -Encoding UTF8 | ConvertFrom-Json
        if (Get-NetTCPConnection | Where-Object { $_.LocalPort -eq [int]$config.CHESS_PORT -and $_.State -eq 'Established' }) {
            throw 'Players connected. Close game clients and try again. No changes saved.'
        }
        $config | Add-Member -NotePropertyName CHESS_MODERATION_API_KEY -NotePropertyValue $key -Force
        $temp = Join-Path $root (New-Guid).ToString()
        $backup = "$temp.bak"
        try {
            $config | ConvertTo-Json | Set-Content -LiteralPath $temp -Encoding UTF8
            [System.IO.File]::Replace($temp, $path, $backup)
            try {
                Restart-Service NT106Chess
                (Get-Service NT106Chess).WaitForStatus('Running', [TimeSpan]::FromSeconds(45))
                $startup = Select-String -LiteralPath $log -SimpleMatch 'Storage=' | Select-Object -Last 1
                if ($startup.Line -notmatch 'Moderation=True') { throw 'Moderation disabled.' }
            } catch {
                [System.IO.File]::Replace($backup, $path, $temp)
                Restart-Service NT106Chess
                throw 'Startup verification failed. Previous configuration restored.'
            }
            Remove-Item -LiteralPath $backup
            Write-Output 'OpenAI moderation check passed. NT106Chess is running. Moderation=True'
        } finally {
            if (Test-Path -LiteralPath $temp) { Remove-Item -LiteralPath $temp }
        }
    } finally {
        $secure.Dispose()
    }
}

Enable-ChatModeration
