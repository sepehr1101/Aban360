[CmdletBinding()]
param([string] $SqlImage)

$ErrorActionPreference = 'Stop'
$project = Join-Path $PSScriptRoot 'Aban360.Legacy1522.SmokeTests.csproj'
$os = docker info --format '{{.OSType}}'
if ($LASTEXITCODE -ne 0 -or $os -ne 'linux') { throw 'Docker Linux engine unavailable.' }
if ([string]::IsNullOrWhiteSpace($SqlImage)) {
    $images = @(docker image ls 'mcr.microsoft.com/mssql/server' --format '{{.Repository}}:{{.Tag}}' | Where-Object { $_ -and $_ -notlike '*:<none>' } | Sort-Object -Unique)
    if ($LASTEXITCODE -ne 0) { throw 'Could not list local SQL Server images.' }
    if ($images -contains 'mcr.microsoft.com/mssql/server:2022-latest') { $SqlImage = 'mcr.microsoft.com/mssql/server:2022-latest' }
    elseif ($images.Count -eq 1) { $SqlImage = $images[0] }
    else { throw "Pass a locally available SQL Server image with -SqlImage. Found: $($images -join ', ')" }
}
docker image inspect $SqlImage --format '{{.Id}}' | Out-Null
if ($LASTEXITCODE -ne 0) { throw 'Specified SQL Server image is not available locally.' }

$oldPort = $env:ABAN360_LEGACY1522_SQL_PORT
$oldPassword = $env:ABAN360_LEGACY1522_SQL_PASSWORD
$oldSaPassword = $env:MSSQL_SA_PASSWORD
$container = $null
try {
    $env:ABAN360_LEGACY1522_SQL_PASSWORD = "Ab1!$([Guid]::NewGuid().ToString('N'))"
    $env:MSSQL_SA_PASSWORD = $env:ABAN360_LEGACY1522_SQL_PASSWORD
    $container = docker run --pull never --detach --rm --publish '127.0.0.1::1433' --env 'ACCEPT_EULA=Y' --env 'MSSQL_PID=Developer' --env MSSQL_SA_PASSWORD $SqlImage
    if ($LASTEXITCODE -ne 0 -or $container -notmatch '^[0-9a-f]{64}$') { throw 'Could not start disposable SQL Server.' }
    $binding = docker port $container '1433/tcp'
    if ($LASTEXITCODE -ne 0 -or $binding -notmatch '^127\.0\.0\.1:(\d+)$') { throw 'Could not determine SQL port.' }
    $env:ABAN360_LEGACY1522_SQL_PORT = $Matches[1]
    Write-Host 'Running Legacy1522 unit tests and isolated SQL Server integration test...'
    dotnet test $project --verbosity minimal -m:1 -nr:false
    if ($LASTEXITCODE -ne 0) { throw 'Legacy1522 tests failed.' }
    Write-Host 'Legacy1522 tests passed.' -ForegroundColor Green
} finally {
    $env:ABAN360_LEGACY1522_SQL_PORT = $oldPort
    $env:ABAN360_LEGACY1522_SQL_PASSWORD = $oldPassword
    $env:MSSQL_SA_PASSWORD = $oldSaPassword
    if ($container -match '^[0-9a-f]{64}$') {
        docker stop $container | Out-Null
        if ($LASTEXITCODE -ne 0) { Write-Warning "Could not stop test container $container." }
    }
}
