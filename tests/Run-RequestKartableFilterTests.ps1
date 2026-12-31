[CmdletBinding()]
param(
    [switch]$NoRestore,
    [switch]$SqlIntegration,
    [string]$SqlImage
)

$ErrorActionPreference = 'Stop'
$testArguments = @('--nologo', '-m:1', '-p:UseSharedCompilation=false', '-clp:ErrorsOnly')
if ($NoRestore) {
    $testArguments += '--no-restore'
}

$projects = @(
    'Aban360.Swagger.SmokeTests/Aban360.Swagger.SmokeTests.csproj'
    'Aban360.ConsolidatedPools.Tests/Aban360.ConsolidatedPools.Tests.csproj'
)

Push-Location -LiteralPath (Split-Path -Parent $PSScriptRoot)
try {
    foreach ($project in $projects) {
        dotnet test (Join-Path $PSScriptRoot $project) @testArguments
        if ($LASTEXITCODE -ne 0) {
            throw "Tests failed for $project."
        }
    }

    if ($SqlIntegration) {
        & (Join-Path $PSScriptRoot 'Aban360.ConsolidatedPools.Tests/Run-DockerIntegration.ps1') -SqlImage $SqlImage
    }
} finally {
    Pop-Location
}
