param([string]$SqlImage)
$ErrorActionPreference = 'Stop'
if ((docker info --format '{{.OSType}}') -ne 'linux' -or $LASTEXITCODE -ne 0) { throw 'Docker Linux engine unavailable.' }
if ([string]::IsNullOrWhiteSpace($SqlImage)) {
    $images = @(docker image ls 'mcr.microsoft.com/mssql/server' --format '{{.Repository}}:{{.Tag}}' | Where-Object { $_ -and $_ -notlike '*:<none>' } | Sort-Object -Unique)
    if ($images.Count -ne 1) { throw 'Pass a locally available SQL Server image with -SqlImage.' }
    $SqlImage = $images[0]
}
docker image inspect $SqlImage --format '{{.Id}}' | Out-Null
if ($LASTEXITCODE -ne 0) { throw 'SQL Server image unavailable locally.' }
$oldReport = $env:ABAN360_HTTP_REPORT_TEST_SQL
$oldWriter = $env:ABAN360_HTTP_METRICS_DISPOSABLE_SQL
$oldPassword = $env:MSSQL_SA_PASSWORD
$container = $null
try {
    $env:MSSQL_SA_PASSWORD = "Ab1!$([Guid]::NewGuid().ToString('N'))"
    $container = docker run --pull never --detach --rm --publish '127.0.0.1::1433' --env 'ACCEPT_EULA=Y' --env MSSQL_SA_PASSWORD $SqlImage
    if ($LASTEXITCODE -ne 0 -or $container -notmatch '^[0-9a-f]{64}$') { throw 'Could not start disposable SQL Server.' }
    $binding = docker port $container '1433/tcp'
    if ($LASTEXITCODE -ne 0 -or $binding -notmatch '^127\.0\.0\.1:(\d+)$') { throw 'Could not determine SQL port.' }
    $port = $Matches[1]
    $connection = "Server=127.0.0.1,$port;Database=master;User Id=sa;Password=$env:MSSQL_SA_PASSWORD;TrustServerCertificate=True;Connect Timeout=3;"
    $ready = $false
    for ($i = 0; $i -lt 60; $i++) {
        $probe = [System.Data.SqlClient.SqlConnection]::new($connection)
        try { $probe.Open(); $ready = $true; break } catch { Start-Sleep -Seconds 2 } finally { $probe.Dispose() }
    }
    if (-not $ready) { throw 'SQL Server did not become ready.' }
    $env:ABAN360_HTTP_REPORT_TEST_SQL = $connection
    $env:ABAN360_HTTP_METRICS_DISPOSABLE_SQL = $connection
    dotnet test (Join-Path $PSScriptRoot 'Aban360.LogViewing.SmokeTests.csproj') --verbosity minimal
    if ($LASTEXITCODE -ne 0) { throw 'HTTP metrics SQL tests failed.' }
} finally {
    $env:ABAN360_HTTP_REPORT_TEST_SQL = $oldReport
    $env:ABAN360_HTTP_METRICS_DISPOSABLE_SQL = $oldWriter
    $env:MSSQL_SA_PASSWORD = $oldPassword
    if ($container -match '^[0-9a-f]{64}$') { docker stop $container | Out-Null }
}
