using System.Reflection;
using Aban360.OldCalcPool.Application.Features.Processing.Services;
using Aban360.OldCalcPool.Domain.Features.Processing.Dto.Commands;
using Aban360.OldCalcPool.Persistence.Features.Processing.Commands.Implementations;
using Xunit;

public sealed class OldCalcPoolPublishTests
{
    [Fact]
    public void ApplicationDomainAndPersistenceShareTheSameAssembly()
    {
        Assembly assembly = typeof(IBillGenerationService).Assembly;
        Assert.Equal("Aban360.OldCalcPool", assembly.GetName().Name);
        Assert.Same(assembly, typeof(BedBesCreateDto).Assembly);
        Assert.Same(assembly, typeof(BedBesCommandService).Assembly);
    }

    [Theory]
    [InlineData("DbSeeder", "DataScript", "BillReturnCause.sql")]
    [InlineData("DbSeeder", "DataScript", "VirtualCategory.sql")]
    [InlineData("Scripts", "Zarib_1404_09_09.sql")]
    [InlineData("Scripts", "S.sql")]
    public void BuildOutputContainsTheSqlScripts(params string[] relativePath) =>
        AssertScriptExists(AppContext.BaseDirectory, relativePath);

    [OldCalcPublishTheory]
    [InlineData("Api")]
    [InlineData("Bridge")]
    public void PublishedHostContainsTheSqlScripts(string host)
    {
        string hostDirectory = Path.Combine(Environment.GetEnvironmentVariable(OldCalcPublishTheoryAttribute.PublishRootVariable)!, host);
        string assembly = Assert.Single(Directory.EnumerateFiles(hostDirectory, "Aban360.OldCalcPool*.dll"));
        Assert.Equal("Aban360.OldCalcPool.dll", Path.GetFileName(assembly));
        AssertScriptExists(hostDirectory, ["DbSeeder", "DataScript", "BillReturnCause.sql"]);
        AssertScriptExists(hostDirectory, ["DbSeeder", "DataScript", "VirtualCategory.sql"]);
        AssertScriptExists(hostDirectory, ["Scripts", "Zarib_1404_09_09.sql"]);
        AssertScriptExists(hostDirectory, ["Scripts", "S.sql"]);
    }

    private static void AssertScriptExists(string outputDirectory, string[] relativePath)
    {
        string path = Path.Combine(outputDirectory, Path.Combine(relativePath));
        Assert.True(File.Exists(path), $"Missing OldCalcPool SQL script: {path}");
        Assert.True(new FileInfo(path).Length > 0, $"Empty OldCalcPool SQL script: {path}");
    }
}

public sealed class OldCalcPublishTheoryAttribute : TheoryAttribute
{
    public const string PublishRootVariable = "ABAN360_OLDCALC_TEST_PUBLISH_ROOT";

    public OldCalcPublishTheoryAttribute()
    {
        if (string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable(PublishRootVariable)))
            Skip = $"Set {PublishRootVariable} to a directory containing Api and Bridge publish outputs.";
    }
}
