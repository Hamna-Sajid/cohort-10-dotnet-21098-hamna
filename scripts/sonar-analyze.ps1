<#
.SYNOPSIS
    Runs the tests with coverage and sends the results to the local SonarQube.
.PARAMETER Target
    all (default), api or client.
.EXAMPLE
    ./scripts/sonar-analyze.ps1
    ./scripts/sonar-analyze.ps1 -Target client
#>
param([ValidateSet('all', 'api', 'client')][string]$Target = 'all')

$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot 'SonarCommon.ps1')

$Url = Get-SonarUrl
$token = (Read-DotEnv)['SONAR_TOKEN']
if (-not $token) { throw 'SONAR_TOKEN is missing from .env. Run scripts/sonar-setup.ps1 first.' }
Wait-Sonar $Url

function Invoke-Step([string]$Description, [scriptblock]$Command) {
    Write-Host "`n==> $Description" -ForegroundColor Cyan
    # Judge native tools by their exit code: Windows PowerShell turns any stderr line into an
    # error record when output is redirected, and the scanners log warnings there.
    $ErrorActionPreference = 'Continue'
    & $Command
    if ($LASTEXITCODE -ne 0) { throw "$Description failed (exit code $LASTEXITCODE)." }
}

Push-Location $RepoRoot
try {
    if ($Target -in 'all', 'api') {
        # Old reports would be picked up by the coverage path pattern.
        Remove-Item -Recurse -Force (Join-Path $RepoRoot 'TestResults') -ErrorAction SilentlyContinue

        Invoke-Step 'Restore the SonarScanner for .NET' { dotnet tool restore }
        Invoke-Step 'Begin API analysis' {
            dotnet dotnet-sonarscanner begin `
                /k:taskmanager-api /n:"Task Manager API" `
                /d:sonar.host.url=$Url /d:sonar.token=$token `
                /d:sonar.cs.opencover.reportsPaths="TestResults/**/coverage.opencover.xml" `
                /d:sonar.exclusions="**/Migrations/**,client/**" `
                /d:sonar.qualitygate.wait=true
        }
        Invoke-Step 'Build' { dotnet build --no-incremental }
        Invoke-Step 'Test with coverage' { dotnet test --no-build --settings coverage.runsettings --results-directory TestResults }
        Invoke-Step 'Send API analysis (waits for the quality gate)' { dotnet dotnet-sonarscanner end /d:sonar.token=$token }
    }

    if ($Target -in 'all', 'client') {
        Push-Location (Join-Path $RepoRoot 'client')
        try {
            Invoke-Step 'Client tests with coverage' { npm run coverage }
            # Settings are in client/sonar-project.properties.
            Invoke-Step 'Send client analysis (waits for the quality gate)' {
                npm run sonar -- "-Dsonar.host.url=$Url" "-Dsonar.token=$token"
            }
        } finally {
            Pop-Location
        }
    }

    Write-Host "`nDone. Results: $Url/projects" -ForegroundColor Green
} finally {
    Pop-Location
}
