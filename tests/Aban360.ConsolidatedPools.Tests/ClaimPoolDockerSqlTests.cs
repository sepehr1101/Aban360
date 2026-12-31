using Aban360.ClaimPool.Persistence.Extensions;
using Aban360.ClaimPool.Persistence.Features.Request.Queries.Contracts;
using Aban360.ClaimPool.Persistence.Migrations;
using Aban360.Common.BaseEntities;
using Aban360.Common.Contracts;
using FluentMigrator.Runner;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

internal static class ClaimPoolDockerSqlTests
{
    internal static async Task RunAsync(string database)
    {
        await using SqlConnection connection = new(database);
        await connection.OpenAsync();
        await using (SqlCommand create = new("CREATE DATABASE [AbAndFazelab]", connection))
        {
            await create.ExecuteNonQueryAsync();
        }
        await using (SqlCommand seed = new("""
            CREATE TABLE [AbAndFazelab].dbo.Status
                (StatusID int, NextTitle nvarchar(50), SummaryDescription nvarchar(50), [Description] nvarchar(50), IsKartable bit);
            INSERT INTO [AbAndFazelab].dbo.Status VALUES
                (0, N'Next step', N'Registered', N'Request registered', 1),
                (12, N'Hidden', N'Hidden', N'Hidden', 0);
            CREATE TABLE [Db70].dbo.T51 (C0 int, C2 nvarchar(50));
            INSERT INTO [Db70].dbo.T51 VALUES (131420, N'Test zone');
            """, connection))
        {
            await seed.ExecuteNonQueryAsync();
        }

        ServiceCollection services = new();
        services.AddSingleton<IConfiguration>(new ConfigurationBuilder().AddInMemoryCollection(
            new Dictionary<string, string?> { ["ConnectionStrings:ReportConnection"] = database }).Build());
        services.AddClaimPoolPersistenceInjections();
        services.AddFluentMigratorCore().ConfigureRunner(runner => runner
            .AddSqlServer().WithGlobalConnectionString(database).ScanIn(typeof(DbInitialDesign).Assembly).For.Migrations());

        await using ServiceProvider provider = services.BuildServiceProvider(validateScopes: true);
        await using AsyncServiceScope scope = provider.CreateAsyncScope();
        IKartableStatusQueryService statuses = scope.ServiceProvider.GetRequiredService<IKartableStatusQueryService>();
        ILegacyZoneLookup zones = scope.ServiceProvider.GetRequiredService<ILegacyZoneLookup>();
        Assert.Equal("Next step", Assert.Single(await statuses.GetIsKartable()).Title);
        IRequestStatusQueryService requestStatuses = scope.ServiceProvider.GetRequiredService<IRequestStatusQueryService>();
        NumericDictionary status = Assert.Single(await requestStatuses.GetKartableStatusesAsync(default));
        Assert.Equal(0, status.Id);
        Assert.Equal("Registered", status.Title);
        NumericDictionary zone = Assert.Single(await zones.Get());
        Assert.Equal(131420, zone.Id);
        Assert.Equal("Test zone", zone.Title);

        IMigrationRunner runner = scope.ServiceProvider.GetRequiredService<IMigrationRunner>();
        runner.MigrateUp();
        runner.MigrateUp();
        await using SqlCommand version = new("SELECT COUNT(*) FROM dbo.VersionInfo WHERE Version = 1403112101", connection);
        Assert.Equal(1, (int)(await version.ExecuteScalarAsync())!);
        await using SqlCommand schema = new("SELECT OBJECT_ID(N'ClaimPool.MeterType', N'U')", connection);
        Assert.IsType<int>(await schema.ExecuteScalarAsync());
    }
}
