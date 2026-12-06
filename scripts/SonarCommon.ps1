# Shared helpers for the SonarQube scripts. Settings live in the git-ignored .env file.

$RepoRoot = Split-Path -Parent $PSScriptRoot
$EnvFile = Join-Path $RepoRoot '.env'

function Read-DotEnv {
    $values = @{}
    if (Test-Path $EnvFile) {
        foreach ($line in Get-Content $EnvFile) {
            if ($line -match '^\s*([A-Za-z_][A-Za-z0-9_]*)\s*=\s*(.*)\s*$') {
                $values[$Matches[1]] = $Matches[2]
            }
        }
    }
    return $values
}

function Set-DotEnvValue([string]$Name, [string]$Value) {
    $lines = @()
    if (Test-Path $EnvFile) { $lines = @(Get-Content $EnvFile) }
    $found = $false
    $lines = $lines | ForEach-Object {
        if ($_ -match "^\s*$Name\s*=") { $found = $true; "$Name=$Value" } else { $_ }
    }
    if (-not $found) { $lines = @($lines) + "$Name=$Value" }
    Set-Content -Path $EnvFile -Value $lines -Encoding ascii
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
