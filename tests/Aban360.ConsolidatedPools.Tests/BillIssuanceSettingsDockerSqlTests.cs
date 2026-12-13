using System.Net;
using Aban360.Common.Db.Extensions;
using Aban360.Common.ApplicationUser;
using Aban360.SystemPool.Application.Extenstions;
using Aban360.SystemPool.Application.Features.Settings.Services;
using Aban360.SystemPool.Domain.Features.Settings.Dto.Output;
using Aban360.SystemPool.Domain.Features.Settings.Exceptions;
using Aban360.SystemPool.Persistence.Extensions;
using Dapper;
using Microsoft.AspNetCore.Http;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

internal static class BillIssuanceSettingsDockerSqlTests
{
    internal static async Task SeedLegacyAsync(string database)
    {
        await using SqlConnection connection = new(database);
        await connection.ExecuteAsync("""
            CREATE TABLE CustomerWarehouse.dbo.BillIssuanceSettings
                (Id tinyint NOT NULL PRIMARY KEY, EnableSingle bit NOT NULL, EnableBatch bit NOT NULL);
            INSERT INTO CustomerWarehouse.dbo.BillIssuanceSettings VALUES (1, 0, 1);
            CREATE TABLE CustomerWarehouse.dbo.BillIssuanceSettingsHistory
            (
                Id bigint NOT NULL PRIMARY KEY, PreviousEnableSingle bit NOT NULL, PreviousEnableBatch bit NOT NULL,
                EnableSingle bit NOT NULL, EnableBatch bit NOT NULL, ChangedBy uniqueidentifier NOT NULL,
                ChangedAtUtc datetime2(7) NOT NULL
            );
            INSERT INTO CustomerWarehouse.dbo.BillIssuanceSettingsHistory
            VALUES (7, 1, 1, 0, 1, '12a559c8-8527-4a43-92a5-4526903ba505', '2026-12-08T10:15:00');
            """);
    }

    internal static async Task RunAsync(string database)
    {
        await using SqlConnection connection = new(database);
        await connection.OpenAsync();
        await connection.ExecuteAsync("""
            CREATE TABLE CustomerWarehouse.dbo.OpLog
            (
                UserId uniqueidentifier, DisplayName nvarchar(200), UserName nvarchar(200),
                Ip nvarchar(45), SystemInfo nvarchar(max), RegisterDateTime datetime2,
                Description nvarchar(max), Scope nvarchar(200)
            );
            """);

        DefaultHttpContext httpContext = new();
        httpContext.Connection.RemoteIpAddress = IPAddress.Loopback;
        httpContext.Request.Headers.UserAgent = "Aban360 test";
        ServiceCollection services = new();
        services.AddSingleton<IHttpContextAccessor>(new HttpContextAccessor { HttpContext = httpContext });
        SqlConnectionStringBuilder reportConnection = new(database) { InitialCatalog = "CustomerWarehouse" };
        services.AddSingleton<IConfiguration>(new ConfigurationBuilder().AddInMemoryCollection(
            new Dictionary<string, string?>
            {
                ["ConnectionStrings:DefaultConnection"] = database,
                ["ConnectionStrings:ReportConnection"] = reportConnection.ConnectionString
            }).Build());
        services.AddCommonDbInjections();
        services.AddSystemPoolApplicationInjections();
        services.AddSystemPoolPersistenceInjections();
        await using ServiceProvider provider = services.BuildServiceProvider();
        await using AsyncServiceScope scope = provider.CreateAsyncScope();
        IBillIssuanceSettingsService service = scope.ServiceProvider.GetRequiredService<IBillIssuanceSettingsService>();
        IAppUser user = new AppUserManual { IsAdmin = true };
        CancellationToken token = CancellationToken.None;
        Assert.Equal(new BillIssuanceSettings(false, true), await service.GetAsync(token));
        Assert.Equal(1, await connection.ExecuteScalarAsync<int>("""
            SELECT COUNT(*) FROM [SystemPool].BillIssuanceSettingsHistory
            WHERE Id = 7 AND PreviousEnableSingle = 1 AND PreviousEnableBatch = 1
                AND EnableSingle = 0 AND EnableBatch = 1
                AND ChangedBy = '12a559c8-8527-4a43-92a5-4526903ba505'
                AND ChangedAtUtc = '2026-12-08T10:15:00';
            """));

        BillIssuanceSettings[] combinations = [new(true, false), new(false, false), new(true, true), new(false, true)];
        foreach (BillIssuanceSettings settings in combinations)
        {
            await service.UpdateAsync(settings, user, token);
            Assert.Equal(settings, await service.GetAsync(token));
            await AssertModeAsync(service, isBatch: false, settings.EnableSingle);
            await AssertModeAsync(service, isBatch: true, settings.EnableBatch);
        }

        await service.UpdateAsync(combinations[^1], user, token);
        Assert.Equal(1, await connection.ExecuteScalarAsync<int>("""
            SELECT COUNT(*) FROM [SystemPool].BillIssuanceSettingsHistory
            WHERE Id = 8 AND PreviousEnableSingle = 0 AND PreviousEnableBatch = 1
                AND EnableSingle = 1 AND EnableBatch = 0 AND ChangedBy = @UserId
                AND ChangedAtUtc BETWEEN DATEADD(minute, -5, SYSUTCDATETIME()) AND SYSUTCDATETIME();
            """, new { user.UserId }));
        Assert.Equal(4, await connection.ExecuteScalarAsync<int>("""
            SELECT COUNT(*) FROM [SystemPool].BillIssuanceSettingsHistory WHERE ChangedBy = @UserId;
            """, new { user.UserId }));
        Assert.Equal(4, await connection.ExecuteScalarAsync<int>("SELECT COUNT(*) FROM CustomerWarehouse.dbo.OpLog"));
        await connection.ExecuteAsync("""
            ALTER TABLE CustomerWarehouse.dbo.OpLog WITH NOCHECK
            ADD CONSTRAINT CK_OpLog_RejectTestInsert CHECK (UserId IS NULL);
            """);
        await Assert.ThrowsAsync<SqlException>(() => service.UpdateAsync(new(false, false), user, token));
        Assert.Equal(new BillIssuanceSettings(false, false), await service.GetAsync(token));
        Assert.Equal(6, await connection.ExecuteScalarAsync<int>("SELECT COUNT(*) FROM [SystemPool].BillIssuanceSettingsHistory"));

        await connection.ExecuteAsync("ALTER TABLE [SystemPool].BillIssuanceSettingsHistory WITH NOCHECK ADD CONSTRAINT CK_History_RejectTestChange CHECK (EnableSingle = 0)");
        await Assert.ThrowsAsync<SqlException>(() => service.UpdateAsync(new(true, false), user, token));
        Assert.Equal(new BillIssuanceSettings(false, false), await service.GetAsync(token));
        Assert.Equal(4, await connection.ExecuteScalarAsync<int>("SELECT COUNT(*) FROM CustomerWarehouse.dbo.OpLog"));
        await connection.ExecuteAsync("DROP TABLE CustomerWarehouse.dbo.OpLog");
        Console.WriteLine("PASS: SystemPool bill issuance settings migration, four flag combinations, history, OpLog and rollback.");
    }

    private static async Task AssertModeAsync(IBillIssuanceSettingsService service, bool isBatch, bool enabled)
    {
        if (enabled)
        {
            await service.EnsureEnabledAsync(isBatch, CancellationToken.None);
        }
        else
        {
            await Assert.ThrowsAsync<BillIssuanceDisabledException>(
                () => service.EnsureEnabledAsync(isBatch, CancellationToken.None));
        }
    }
}
