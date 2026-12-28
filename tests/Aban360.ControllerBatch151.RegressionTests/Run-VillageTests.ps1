$ErrorActionPreference = 'Stop'
$previousConnection = $env:ABAN360_INSTALLATION_SQL_TEST_CONNECTION
$previousPassword = $env:MSSQL_SA_PASSWORD
$env:MSSQL_SA_PASSWORD = 'Ab!9' + [guid]::NewGuid().ToString('N')
$name = 'aban-village-' + [guid]::NewGuid().ToString('N')
$results = Join-Path $env:TEMP $name
$created = $false
Push-Location (Resolve-Path "$PSScriptRoot\..\..")
try {
    docker info --format '{{.ServerVersion}}'
    if ($LASTEXITCODE) { throw 'Docker is unavailable.' }
    docker run -d --name $name -e ACCEPT_EULA=Y -e MSSQL_PID=Developer -e MSSQL_SA_PASSWORD -p 127.0.0.1::1433 mcr.microsoft.com/mssql/server:2022-latest
    if ($LASTEXITCODE) { throw 'SQL Server container creation failed.' }
    $created = $true
    $endpoint = docker port $name 1433/tcp
    if ($endpoint -notmatch '^127\.0\.0\.1:(\d+)$') { throw 'Missing local SQL port.' }
    $port = $Matches[1]
    $ready = $false
    for ($i = 0; $i -lt 60; $i++) {
        docker exec $name sh -c 'export SQLCMDPASSWORD=$MSSQL_SA_PASSWORD; tool=/opt/mssql-tools18/bin/sqlcmd; [ -x $tool ] || tool=/opt/mssql-tools/bin/sqlcmd; $tool -S localhost -U sa -C -l 2 -b -Q SELECT\ 1 >/dev/null 2>&1'
        if ($LASTEXITCODE -eq 0) { $ready = $true; break }
        Start-Sleep -Seconds 2
    }
    if (!$ready) { docker logs --tail 20 $name; throw 'SQL Server did not become ready.' }
    $env:ABAN360_INSTALLATION_SQL_TEST_CONNECTION = "Server=127.0.0.1,$port;Database=master;User ID=sa;Password=$env:MSSQL_SA_PASSWORD;TrustServerCertificate=True"
    dotnet test "$PSScriptRoot\Aban360.ControllerBatch151.RegressionTests.csproj" -m:1 --results-directory $results --logger 'trx;LogFileName=village.trx' --logger 'console;verbosity=normal'
    if ($LASTEXITCODE) { throw 'Build or tests failed.' }
    [xml]$report = Get-Content -LiteralPath (Join-Path $results 'village.trx') -Raw
    foreach ($test in 'VillageSourcesAndNullsArePreservedInSqlServer','MemberDatesArePairedAndIssuedWaterDatesAreLocked') {
        $passed = $report.TestRun.Results.UnitTestResult | Where-Object { $_.testName -like "*.$test" -and $_.outcome -eq 'Passed' }
        if (!$passed) { throw "Required SQL test did not pass: $test" }
        Write-Host "PASS $test" -ForegroundColor Green
    }
}
finally {
    $env:ABAN360_INSTALLATION_SQL_TEST_CONNECTION = $previousConnection
    $env:MSSQL_SA_PASSWORD = $previousPassword
    Pop-Location
    if ($created) { docker rm -f -v $name | Out-Null }
}
