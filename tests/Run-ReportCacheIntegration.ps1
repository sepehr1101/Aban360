[CmdletBinding()]
param([switch]$NoRestore)

$ErrorActionPreference = 'Stop'
$testArguments = @('--nologo', '-m:1', '-p:UseSharedCompilation=false', '-clp:ErrorsOnly')
if ($NoRestore) {
    $testArguments += '--no-restore'
}

Push-Location -LiteralPath (Split-Path -Parent $PSScriptRoot)
try {
    dotnet test 'tests/Aban360.ReportGeneration.SmokeTests/Aban360.ReportGeneration.SmokeTests.csproj' @testArguments --filter 'FullyQualifiedName~PendingPaymentsExcelUsesReportCache'
    if ($LASTEXITCODE -ne 0) {
        throw 'Pending-payments Excel cache integration test failed.'
    }

    dotnet test 'tests/Aban360.Swagger.SmokeTests/Aban360.Swagger.SmokeTests.csproj' @testArguments --filter 'FullyQualifiedName~DashboardRoleAndDispatch'
    if ($LASTEXITCODE -ne 0) {
        throw 'HTTP dashboard cache integration test failed.'
    }
} finally {
    Pop-Location
}
