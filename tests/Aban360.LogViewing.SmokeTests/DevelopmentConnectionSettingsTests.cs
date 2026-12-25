using Aban360.Common.Db.Extensions;
using Microsoft.AspNetCore.Builder;
using Microsoft.Extensions.Configuration;
using Xunit;

public sealed class DevelopmentConnectionSettingsTests
{
    [Theory]
    [InlineData("Development", "development-default", "development-report")]
    [InlineData("Production", "base-default", "base-report")]
    public void EnvironmentConfigurationIsUsedByConnectionInfo(string environment, string expectedDefault, string expectedReport)
    {
        string directory = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        try
        {
            File.WriteAllText(Path.Combine(directory, "appsettings.json"), """
                { "ConnectionStrings": { "DefaultConnection": "base-default", "ReportConnection": "base-report", "DockerTestConnection": "base-docker" }, "IsIntegrationTest": false }
                """);
            File.WriteAllText(Path.Combine(directory, "appsettings.Development.json"), """
                { "ConnectionStrings": { "DefaultConnection": "development-default", "ReportConnection": "development-report" } }
                """);

            WebApplicationBuilder builder = WebApplication.CreateBuilder(new WebApplicationOptions
            {
                EnvironmentName = environment,
                ContentRootPath = directory,
                Args = []
            });
            using ConfigurationManager configuration = builder.Configuration;

            Assert.Equal(expectedDefault, configuration.GetConnectionString("DefaultConnection"));
            Assert.Equal(expectedReport, configuration.GetConnectionString("ReportConnection"));
            Assert.Equal(expectedDefault, MigrationRunner.GetConnectionInfo(configuration).Item1);

            configuration["IsIntegrationTest"] = "true";
            Assert.Equal("base-docker", MigrationRunner.GetConnectionInfo(configuration).Item1);
        }
        finally
        {
            File.Delete(Path.Combine(directory, "appsettings.json"));
            File.Delete(Path.Combine(directory, "appsettings.Development.json"));
            Directory.Delete(directory);
        }
    }
}
