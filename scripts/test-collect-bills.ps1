[CmdletBinding()]
param([switch]$WithDocker)
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
Push-Location $root
$container = $null
$oldTestConnection = $env:ABAN360_COLLECTBILLS_TEST_SQL
try {
    Remove-Item Env:ABAN360_COLLECTBILLS_TEST_SQL -ErrorAction SilentlyContinue
    dotnet build .\Aban360.Api\Aban360.Api.csproj -m:1 --configuration Debug
    if ($LASTEXITCODE -ne 0) { throw 'API build failed.' }
    if ($WithDocker) {
        docker version --format '{{.Server.Version}}'
        if ($LASTEXITCODE -ne 0) { throw 'Docker is unavailable.' }
        $containerName = 'aban360-collectbills-test-' + [Guid]::NewGuid().ToString('N').Substring(0,12)
        $password = 'Aban!9' + [Guid]::NewGuid().ToString('N')
        $container = docker run --detach --rm --name $containerName -e ACCEPT_EULA=Y -e MSSQL_PID=Developer -e "MSSQL_SA_PASSWORD=$password" -p '127.0.0.1::1433' mcr.microsoft.com/mssql/server:2022-latest
        if ($LASTEXITCODE -ne 0 -or -not $container) { throw 'Could not start disposable SQL Server.' }
        $binding = docker port $container 1433/tcp | Select-Object -First 1
        if ($binding -notmatch '^127\.0\.0\.1:(\d+)$') { throw "Unexpected SQL port binding: $binding" }
        $port = $Matches[1]
        $ready = $false
        for ($i = 0; $i -lt 90; $i++) {
            $logs = docker logs $container 2>&1 | Out-String
            if ($logs -match 'SQL Server is now ready for client connections') { $ready = $true; break }
            Start-Sleep -Seconds 2
        }
        if (-not $ready) { throw 'SQL Server failed to become ready.' }
        $env:ABAN360_COLLECTBILLS_TEST_SQL = "Server=127.0.0.1,$port;Database=master;User ID=sa;Password=$password;TrustServerCertificate=True;Encrypt=True;Connect Timeout=30;"
    }
    dotnet test .\tests\Aban360.CollectBillsConsolidation.RegressionTests\Aban360.CollectBillsConsolidation.RegressionTests.csproj -m:1 --configuration Debug --logger 'console;verbosity=detailed'
    if ($LASTEXITCODE -ne 0) { throw 'CollectBills tests failed.' }
}
finally {
    if ($container) { docker rm -f $container | Out-Null }
    if ($null -eq $oldTestConnection) { Remove-Item Env:ABAN360_COLLECTBILLS_TEST_SQL -ErrorAction SilentlyContinue }
    else { $env:ABAN360_COLLECTBILLS_TEST_SQL = $oldTestConnection }
    Pop-Location
}
