<#
.SYNOPSIS
    One-time setup of the local SonarQube: admin password, projects and an analysis token.
.DESCRIPTION
    Safe to run again. Writes SONAR_ADMIN_PASSWORD (if missing) and SONAR_TOKEN to the
    git-ignored .env file. Start SonarQube first: docker compose --profile quality up -d
#>
$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot 'SonarCommon.ps1')

$Url = Get-SonarUrl
Wait-Sonar $Url

function New-BasicHeader([string]$User, [string]$Password) {
    $pair = [Convert]::ToBase64String([Text.Encoding]::UTF8.GetBytes("${User}:${Password}"))
    return @{ Authorization = "Basic $pair" }
}

function Test-Login([hashtable]$Headers) {
    try { return (Invoke-RestMethod "$Url/api/authentication/validate" -Headers $Headers).valid } catch { return $false }
}

# 1. Admin password: SonarQube starts with admin/admin and requires changing it.
$config = Read-DotEnv
$password = $config['SONAR_ADMIN_PASSWORD']
if (-not $password) {
    # 12+ characters with upper, lower, digit and symbol, as SonarQube requires.
    $chars = 'ABCDEFGHJKLMNPQRSTUVWXYZabcdefghijkmnpqrstuvwxyz23456789'
    $bytes = New-Object byte[] 20
    $rng = [Security.Cryptography.RandomNumberGenerator]::Create()
    try { $rng.GetBytes($bytes) } finally { $rng.Dispose() }
    $random = -join ($bytes | ForEach-Object { $chars[$_ % $chars.Length] })
    $password = "Sq-$random-9a"
    Set-DotEnvValue 'SONAR_ADMIN_PASSWORD' $password
    Write-Host 'Generated an admin password and saved it to .env (SONAR_ADMIN_PASSWORD).'
}

$admin = New-BasicHeader 'admin' $password
if (-not (Test-Login $admin)) {
    $default = New-BasicHeader 'admin' 'admin'
    if (-not (Test-Login $default)) {
        throw 'Cannot sign in as admin with SONAR_ADMIN_PASSWORD from .env or the default password.'
    }
    Invoke-RestMethod "$Url/api/users/change_password" -Method Post -Headers $default `
        -Body @{ login = 'admin'; previousPassword = 'admin'; password = $password } | Out-Null
    Write-Host 'Changed the default admin password.'
}

# 2. Projects (one for the API, one for the React client).
$projects = @(
    @{ key = 'taskmanager-api'; name = 'Task Manager API' },
    @{ key = 'taskmanager-client'; name = 'Task Manager Client' }
)
foreach ($project in $projects) {
    $existing = Invoke-RestMethod "$Url/api/projects/search?projects=$($project.key)" -Headers $admin
    if ($existing.paging.total -eq 0) {
        Invoke-RestMethod "$Url/api/projects/create" -Method Post -Headers $admin `
            -Body @{ project = $project.key; name = $project.name; mainBranch = 'develop' } | Out-Null
        Write-Host "Created project $($project.key)."
    }
}

# 3. Rules: project profiles built on "Sonar way comprehensive" (the default "core" profile
#    leaves out most maintainability rules). Rules switched off for this codebase are listed in
#    $DisabledRules with the reason, so the choice is visible and reviewable.
$ProfileName = 'TaskManager'
$DisabledRules = @{
    # language = @{ rule key = reason }
}

function Get-Profile([string]$Language, [string]$Name) {
    $found = Invoke-RestMethod "$Url/api/qualityprofiles/search?language=$Language" -Headers $admin
    return $found.profiles | Where-Object { $_.name -eq $Name } | Select-Object -First 1
}

$profiles = @{ cs = @('taskmanager-api'); ts = @('taskmanager-client'); js = @('taskmanager-client'); css = @('taskmanager-client') }
foreach ($language in $profiles.Keys) {
    if (-not (Get-Profile $language $ProfileName)) {
        Invoke-RestMethod "$Url/api/qualityprofiles/create" -Method Post -Headers $admin `
            -Body @{ language = $language; name = $ProfileName } | Out-Null
        Write-Host "Created the $language quality profile '$ProfileName'."
    }
    Invoke-RestMethod "$Url/api/qualityprofiles/change_parent" -Method Post -Headers $admin `
        -Body @{ language = $language; qualityProfile = $ProfileName; parentQualityProfile = 'Sonar way comprehensive' } | Out-Null

    $profileKey = (Get-Profile $language $ProfileName).key
    if ($DisabledRules.ContainsKey($language)) {
        foreach ($rule in $DisabledRules[$language].Keys) {
            Invoke-RestMethod "$Url/api/qualityprofiles/deactivate_rule" -Method Post -Headers $admin `
                -Body @{ key = $profileKey; rule = $rule } | Out-Null
        }
    }

    foreach ($project in $profiles[$language]) {
        Invoke-RestMethod "$Url/api/qualityprofiles/add_project" -Method Post -Headers $admin `
            -Body @{ language = $language; qualityProfile = $ProfileName; project = $project } | Out-Null
    }
}

# 4. Quality gate on overall code, so it means something from the first analysis on.
$GateName = 'TaskManager'
$gates = Invoke-RestMethod "$Url/api/qualitygates/list" -Headers $admin
$gate = $gates.qualitygates | Where-Object { $_.name -eq $GateName }
if (-not $gate) {
    Invoke-RestMethod "$Url/api/qualitygates/create" -Method Post -Headers $admin -Body @{ name = $GateName } | Out-Null
    Write-Host "Created the quality gate '$GateName'."
}

# Conditions are checked on every run, not only when the gate is new, so a run that stopped
# halfway is completed next time and existing conditions are never duplicated.
$conditions = @(
    @{ metric = 'coverage'; op = 'LT'; error = '80' },
    @{ metric = 'duplicated_lines_density'; op = 'GT'; error = '3' },
    @{ metric = 'reliability_rating'; op = 'GT'; error = '1' },
    @{ metric = 'security_rating'; op = 'GT'; error = '1' },
    @{ metric = 'sqale_rating'; op = 'GT'; error = '1' },
    @{ metric = 'security_hotspots_reviewed'; op = 'LT'; error = '100' }
)
$existing = (Invoke-RestMethod "$Url/api/qualitygates/show?name=$GateName" -Headers $admin).conditions
foreach ($condition in $conditions) {
    $current = $existing | Where-Object { $_.metric -eq $condition.metric } | Select-Object -First 1
    if (-not $current) {
        Invoke-RestMethod "$Url/api/qualitygates/create_condition" -Method Post -Headers $admin `
            -Body ($condition + @{ gateName = $GateName }) | Out-Null
        Write-Host "Added the '$($condition.metric)' condition to '$GateName'."
    } elseif ($current.op -ne $condition.op -or "$($current.error)" -ne $condition.error) {
        Invoke-RestMethod "$Url/api/qualitygates/update_condition" -Method Post -Headers $admin `
            -Body ($condition + @{ id = $current.id }) | Out-Null
        Write-Host "Updated the '$($condition.metric)' condition on '$GateName'."
    }
}
foreach ($project in $projects) {
    Invoke-RestMethod "$Url/api/qualitygates/select" -Method Post -Headers $admin `
        -Body @{ gateName = $GateName; projectKey = $project.key } | Out-Null
}

# 5. Analysis token.
$token = $config['SONAR_TOKEN']
$tokenWorks = $token -and (Test-Login @{ Authorization = "Bearer $token" })
if (-not $tokenWorks) {
    $name = 'local-analysis-' + (Get-Date -Format 'yyyyMMdd-HHmmss')
    $generated = Invoke-RestMethod "$Url/api/user_tokens/generate" -Method Post -Headers $admin `
        -Body @{ name = $name; type = 'GLOBAL_ANALYSIS_TOKEN' }
    Set-DotEnvValue 'SONAR_TOKEN' $generated.token
    Write-Host 'Created an analysis token and saved it to .env (SONAR_TOKEN).'
}

Write-Host "SonarQube is ready at $Url (user admin, password in .env). Run scripts/sonar-analyze.ps1 next."
