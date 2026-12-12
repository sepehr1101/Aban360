param([string]$SqlImage)

$ErrorActionPreference = 'Stop'
$project = Join-Path $PSScriptRoot 'Aban360.MergedControllers.SmokeTests.csproj'
$dockerOs = docker info --format '{{.OSType}}'
if ($LASTEXITCODE -ne 0 -or $dockerOs -ne 'linux') {
    throw 'Docker Linux containers are required.'
}

if ([string]::IsNullOrWhiteSpace($SqlImage)) {
    $images = @(docker image ls 'mcr.microsoft.com/mssql/server' --format '{{.Repository}}:{{.Tag}}' |
        Where-Object { $_ -and $_ -notlike '*:<none>' } | Sort-Object -Unique)
    if ($LASTEXITCODE -ne 0 -or $images.Count -ne 1) {
        throw "Pass the local SQL Server image via -SqlImage. Images: $($images -join ', ')"
    }
    $SqlImage = $images[0]
}
docker image inspect $SqlImage --format '{{.Id}}' | Out-Null
if ($LASTEXITCODE -ne 0) { throw 'The SQL Server image is not available locally.' }

$oldConnection = $env:ABAN360_OLDCALC_TEST_SQL
$oldPassword = $env:MSSQL_SA_PASSWORD
$container = $null
try {
    $env:MSSQL_SA_PASSWORD = "Ab1!$([Guid]::NewGuid().ToString('N'))"
    $container = docker run --pull never --detach --rm --publish '127.0.0.1::1433' --env 'ACCEPT_EULA=Y' --env MSSQL_SA_PASSWORD $SqlImage
    if ($LASTEXITCODE -ne 0 -or $container -notmatch '^[0-9a-f]{64}$') {
        throw 'Could not start disposable SQL Server.'
    }
    $binding = docker port $container '1433/tcp'
    if ($LASTEXITCODE -ne 0 -or $binding -notmatch '^127\.0\.0\.1:(\d+)$') {
        throw 'Could not find the test SQL Server port.'
    }
    $port = $Matches[1]
    $env:ABAN360_OLDCALC_TEST_SQL = "Server=127.0.0.1,$port;Database=master;User ID=sa;Password=$env:MSSQL_SA_PASSWORD;Encrypt=True;TrustServerCertificate=True;Connection Timeout=10"

    $sqlcmd = '/opt/mssql-tools18/bin/sqlcmd'
    docker exec $container test -x $sqlcmd
    if ($LASTEXITCODE -ne 0) { $sqlcmd = '/opt/mssql-tools/bin/sqlcmd' }
    $ready = $false
    for ($attempt = 0; $attempt -lt 60; $attempt++) {
        # Avoid treating normal startup/login errors as terminating PowerShell errors.
        $previousPreference = $ErrorActionPreference
        try {
            $ErrorActionPreference = 'Continue'
            docker exec $container $sqlcmd -S localhost -U sa -P $env:MSSQL_SA_PASSWORD -C -l 2 -b -Q 'SELECT 1' 2>&1 | Out-Null
            $ready = ($LASTEXITCODE -eq 0)
        }
        finally {
            $ErrorActionPreference = $previousPreference
        }
        if ($ready) { break }
        Start-Sleep -Seconds 2
    }
    if (-not $ready) { throw 'SQL Server did not become ready.' }

    dotnet test $project --filter 'FullyQualifiedName~BillWarehouseInsertColumnTests|FullyQualifiedName~BillBalanceTransactionTests|FullyQualifiedName~BatchBillMappingTests|FullyQualifiedName~UnconfirmedReturnCauseTests|FullyQualifiedName~SubscriptionCardexDescriptionTests' --verbosity minimal
    if ($LASTEXITCODE -ne 0) { throw 'Bill warehouse insert regression tests failed.' }
}
finally {
    $env:ABAN360_OLDCALC_TEST_SQL = $oldConnection
    $env:MSSQL_SA_PASSWORD = $oldPassword
    if ($container -match '^[0-9a-f]{64}$') {
        docker stop $container | Out-Null
        if ($LASTEXITCODE -ne 0) { Write-Warning "Could not stop test container $container." }
    }
}
