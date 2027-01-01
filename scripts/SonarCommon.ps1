# Shared helpers for the SonarQube scripts. Settings live in the git-ignored .env file.

$RepoRoot = Split-Path -Parent $PSScriptRoot
$EnvFile = Join-Path $RepoRoot '.env'

# .env is read and written as UTF-8 without a byte-order mark (what Docker Compose expects), so
# saving one setting never changes the characters of another, such as MSSQL_SA_PASSWORD.
$Utf8NoBom = New-Object System.Text.UTF8Encoding($false)

function Read-DotEnvLines {
    if (Test-Path $EnvFile) { return @([System.IO.File]::ReadAllLines($EnvFile, $Utf8NoBom)) }
    return @()
}

function Read-DotEnv {
    $values = @{}
    if (Test-Path $EnvFile) {
        foreach ($line in Read-DotEnvLines) {
            if ($line -match '^\s*([A-Za-z_][A-Za-z0-9_]*)\s*=\s*(.*)\s*$') {
                $values[$Matches[1]] = $Matches[2]
            }
        }
    }
    return $values
}

function Set-DotEnvValue([string]$Name, [string]$Value) {
    $found = $false
    $lines = @(Read-DotEnvLines | ForEach-Object {
        if ($_ -match "^\s*$Name\s*=") { $found = $true; "$Name=$Value" } else { $_ }
    })
    if (-not $found) { $lines = $lines + "$Name=$Value" }
    [System.IO.File]::WriteAllLines($EnvFile, [string[]]$lines, $Utf8NoBom)
}

function Get-SonarUrl {
    $config = Read-DotEnv
    $port = if ($config['SONAR_PORT']) { $config['SONAR_PORT'] } else { '9100' }
    return "http://localhost:$port"
}

function Wait-Sonar([string]$Url) {
    Write-Host "Waiting for SonarQube at $Url ..."
    for ($i = 0; $i -lt 60; $i++) {
        try {
            $status = Invoke-RestMethod "$Url/api/system/status" -TimeoutSec 5
            if ($status.status -eq 'UP') { return }
        } catch { }
        Start-Sleep -Seconds 5
    }
    throw "SonarQube is not up at $Url. Start it with: docker compose --profile quality up -d"
}
