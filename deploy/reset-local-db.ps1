[CmdletBinding(SupportsShouldProcess)]
param(
    [ValidatePattern('^[a-zA-Z0-9][a-zA-Z0-9_.-]*$')]
    [string]$BackendContainer = 'rmgevents-corebackend',

    [ValidatePattern('^[a-zA-Z0-9][a-zA-Z0-9_.-]*$')]
    [string]$PostgresContainer = 'dadb',

    [ValidatePattern('^[a-zA-Z_][a-zA-Z0-9_]*$')]
    [string]$ExpectedDatabase = 'rmgevents',

    [ValidatePattern('^[a-zA-Z_][a-zA-Z0-9_]*$')]
    [string]$Schema = 'corebackend',

    [switch]$Force
)

$ErrorActionPreference = 'Stop'

function Invoke-Docker {
    param(
        [Parameter(Mandatory)]
        [string[]]$DockerArguments,

        [Parameter(Mandatory)]
        [string]$Operation
    )

    $previousErrorActionPreference = $ErrorActionPreference
    try {
        $ErrorActionPreference = 'Continue'
        $output = & docker @DockerArguments 2>&1
        $exitCode = $LASTEXITCODE
    }
    finally {
        $ErrorActionPreference = $previousErrorActionPreference
    }

    if ($exitCode -ne 0) {
        $details = ($output | ForEach-Object { $_.ToString() }) -join [Environment]::NewLine
        throw "$Operation failed.$([Environment]::NewLine)$details"
    }

    return $output
}

function Get-ContainerInspection {
    param(
        [Parameter(Mandatory)]
        [string]$Container
    )

    $json = (Invoke-Docker -DockerArguments @('inspect', $Container) -Operation "Inspecting container '$Container'") -join [Environment]::NewLine
    return @($json | ConvertFrom-Json)[0]
}

function Get-EnvironmentMap {
    param(
        [AllowNull()]
        [object[]]$Entries
    )

    $environment = @{}
    foreach ($entry in $Entries) {
        $separator = $entry.IndexOf('=')
        if ($separator -gt 0) {
            $environment[$entry.Substring(0, $separator)] = $entry.Substring($separator + 1)
        }
    }

    return $environment
}

function Get-ConnectionStringMap {
    param(
        [Parameter(Mandatory)]
        [string]$ConnectionString
    )

    $settings = @{}
    foreach ($entry in $ConnectionString.Split(';', [System.StringSplitOptions]::RemoveEmptyEntries)) {
        $separator = $entry.IndexOf('=')
        if ($separator -gt 0) {
            $settings[$entry.Substring(0, $separator).Trim()] = $entry.Substring($separator + 1).Trim()
        }
    }

    return $settings
}

function Invoke-Psql {
    param(
        [Parameter(Mandatory)]
        [string]$Sql,

        [switch]$TuplesOnly
    )

    $dockerArguments = @('exec')
    if (-not [string]::IsNullOrWhiteSpace($script:DatabasePassword)) {
        $dockerArguments += @('-e', "PGPASSWORD=$script:DatabasePassword")
    }

    $dockerArguments += @($PostgresContainer, 'psql', '--set=ON_ERROR_STOP=1', '--username', $script:DatabaseUser, '--dbname', $script:DatabaseName)
    if ($TuplesOnly) {
        $dockerArguments += @('--tuples-only', '--no-align')
    }
    $dockerArguments += @('--command', $Sql)

    return Invoke-Docker -DockerArguments $dockerArguments -Operation 'Executing PostgreSQL command'
}

if (-not (Get-Command docker -ErrorAction SilentlyContinue)) {
    throw 'Docker CLI is not available.'
}

$composeFile = Join-Path $PSScriptRoot 'docker-compose.local.yml'
$environmentFile = Join-Path $PSScriptRoot '.env'
if (-not (Test-Path -LiteralPath $composeFile -PathType Leaf)) {
    throw "Local compose file was not found: $composeFile"
}
if (-not (Test-Path -LiteralPath $environmentFile -PathType Leaf)) {
    throw "Compose environment file was not found: $environmentFile"
}

$composeText = Get-Content -LiteralPath $composeFile -Raw
if ($composeText -notmatch '(?m)^\s+ASPNETCORE_ENVIRONMENT:\s*Development\s*$') {
    throw 'docker-compose.local.yml does not configure the backend for Development. Database reset is blocked.'
}
if ($composeText -notmatch "(?m)^\s+container_name:\s*$([regex]::Escape($BackendContainer))\s*$") {
    throw "docker-compose.local.yml does not define the expected backend container '$BackendContainer'."
}

$connectionMatch = [regex]::Match($composeText, '(?m)^\s+ConnectionStrings__Postgres:\s*(?<Connection>.+?)\s*$')
if (-not $connectionMatch.Success) {
    throw 'docker-compose.local.yml does not define ConnectionStrings__Postgres.'
}

$connectionString = $connectionMatch.Groups['Connection'].Value.Trim('''', '"')
$databaseSettings = Get-ConnectionStringMap -ConnectionString $connectionString
$script:DatabaseName = $databaseSettings['Database']
$script:DatabaseUser = $databaseSettings['Username']
$script:DatabasePassword = $databaseSettings['Password']

if ($script:DatabaseName -ne $ExpectedDatabase) {
    throw "Local compose points to database '$($script:DatabaseName)', but '$ExpectedDatabase' was expected. Database reset is blocked."
}
if ([string]::IsNullOrWhiteSpace($script:DatabaseUser)) {
    throw 'PostgreSQL username is missing from the local compose connection string.'
}

$postgres = Get-ContainerInspection -Container $PostgresContainer
if ($postgres.Config.Image -notmatch '^postgres(?:[:@]|$)') {
    throw "Container '$PostgresContainer' does not use a PostgreSQL image. Database reset is blocked."
}
if (-not $postgres.State.Running) {
    throw "PostgreSQL container '$PostgresContainer' is not running."
}

$target = "schema '$Schema' in database '$($script:DatabaseName)' via container '$PostgresContainer'"
if (-not $PSCmdlet.ShouldProcess($target, 'Reset local database and reapply all EF Core migrations')) {
    return
}

if (-not $Force) {
    Write-Warning "All application data in $target will be permanently deleted."
    $confirmation = Read-Host "Type RESET $($script:DatabaseName) to continue"
    if ($confirmation -cne "RESET $($script:DatabaseName)") {
        throw 'Database reset was cancelled.'
    }
}

$backendNames = @(Invoke-Docker -DockerArguments @('ps', '--all', '--filter', "name=^/$BackendContainer$", '--format', '{{.Names}}') -Operation 'Looking for backend container')
$backendExists = $backendNames -contains $BackendContainer
$backendWasRunning = $false
if ($backendExists) {
    $backend = Get-ContainerInspection -Container $BackendContainer
    $backendWasRunning = [bool]$backend.State.Running
    $backendEnvironment = Get-EnvironmentMap -Entries $backend.Config.Env
    $composeFiles = $backend.Config.Labels.'com.docker.compose.project.config_files'
    if ($backendEnvironment['ASPNETCORE_ENVIRONMENT'] -ne 'Development' -or
        [string]::IsNullOrWhiteSpace($composeFiles) -or
        $composeFiles -notlike '*docker-compose.local.yml*') {
        throw "Existing container '$BackendContainer' is not a local Development container. Database reset is blocked."
    }
}

$backendWasStopped = $false

try {
    if ($backendWasRunning) {
        Write-Host "Stopping backend container '$BackendContainer'..."
        $null = Invoke-Docker -DockerArguments @('stop', '--time', '20', $BackendContainer) -Operation 'Stopping backend container'
        $backendWasStopped = $true
    }

    Write-Host "Dropping application schema '$Schema'..."
    $null = Invoke-Psql -Sql "DROP SCHEMA IF EXISTS `"$Schema`" CASCADE;"
}
catch {
    if ($backendWasStopped) {
        Write-Warning 'Reset failed. Starting the backend container again.'
        $null = Invoke-Docker -DockerArguments @('start', $BackendContainer) -Operation 'Restoring backend container'
    }
    throw
}

Write-Host "Creating or starting backend container '$BackendContainer' to apply migrations..."
$null = Invoke-Docker -DockerArguments @(
    'compose', '--env-file', $environmentFile, '-f', $composeFile,
    'up', '-d', '--no-deps', 'corebackend'
) -Operation 'Starting backend through local Docker Compose'

$portLines = Invoke-Docker -DockerArguments @('port', $BackendContainer, '8080/tcp') -Operation 'Reading backend port mapping'
$backendPort = $null
foreach ($line in $portLines) {
    if ($line.ToString() -match ':(?<Port>[0-9]+)$') {
        $backendPort = $Matches.Port
        break
    }
}
if ([string]::IsNullOrWhiteSpace($backendPort)) {
    throw "Backend container '$BackendContainer' has no published port for 8080/tcp."
}

$healthUrl = "http://localhost:$backendPort/health"
$deadline = [DateTime]::UtcNow.AddSeconds(120)
$healthy = $false
do {
    try {
        $response = Invoke-RestMethod -Uri $healthUrl -Method Get -TimeoutSec 3
        if ($response.status -eq 'ok') {
            $healthy = $true
            break
        }
    }
    catch {
        Start-Sleep -Seconds 1
    }
} while ([DateTime]::UtcNow -lt $deadline)

if (-not $healthy) {
    throw "Backend did not become healthy within 120 seconds. Check: docker logs --tail 100 $BackendContainer"
}

$validationSql = "SELECT (SELECT COUNT(*) FROM pg_catalog.pg_tables WHERE schemaname = '$Schema' AND tablename = '__EFMigrationsHistory')::text || ':' || (SELECT COUNT(*) FROM $Schema.logins WHERE login = 'admin')::text;"
$validationLines = @((Invoke-Psql -Sql $validationSql -TuplesOnly) | ForEach-Object { $_.ToString().Trim() } | Where-Object { $_ })
$validationResult = $validationLines[-1]
if ($validationResult -ne '1:1') {
    throw "Database validation failed. Expected the migration history table and one bootstrap admin, got '$validationResult'."
}

Write-Host "Database reset completed: migration history is present, bootstrap login 'admin' restored."
Write-Host "Backend is healthy at http://localhost:$backendPort"
