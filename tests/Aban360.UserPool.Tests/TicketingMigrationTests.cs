using System.Reflection;
using Dapper;
using FluentMigrator.Runner;
using FluentMigrator.Runner.Initialization;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.DependencyInjection;
using Xunit;
using TicketingMigration = Aban360.UserPool.Persistence.Migrations.Ticketing;
using UserPoolInitialMigration = Aban360.UserPool.Persistence.Migrations.DbInitialDesign;
using ProductionMigrationRunner = Aban360.Common.Db.Extensions.MigrationRunner;

namespace Aban360.UserPool.Tests;

public sealed class TicketingMigrationTests
{
    private const long InitialVersion = 1403082101;
    private const long TicketingVersion = 1405080401;

    [Fact]
    public void ProductionRunnerFindsBothUserPoolMigrationsWithoutOpeningSql()
    {
        Assembly userPool = typeof(TicketingMigration).Assembly;
        MethodInfo createServices = typeof(ProductionMigrationRunner).GetMethod("CreateServices", BindingFlags.Static | BindingFlags.NonPublic)!;
        using ServiceProvider services = (ServiceProvider)createServices.Invoke(null, [new ServiceCollection(), HostRegistration.IsolatedConnection])!;
        using IServiceScope scope = services.CreateScope();
        IFilteringMigrationSource source = scope.ServiceProvider.GetRequiredService<IFilteringMigrationSource>();
        Type[] migrations = source.GetMigrations(type => type == typeof(UserPoolInitialMigration) || type == typeof(TicketingMigration))
            .Select(migration => migration.GetType()).ToArray();

        Assert.Equal(InitialVersion, Assert.Single(migrations, type => type == typeof(UserPoolInitialMigration))
            .GetCustomAttribute<FluentMigrator.MigrationAttribute>()!.Version);
        Assert.Equal(TicketingVersion, Assert.Single(migrations, type => type == typeof(TicketingMigration))
            .GetCustomAttribute<FluentMigrator.MigrationAttribute>()!.Version);
        Assert.Same(userPool, typeof(UserPoolInitialMigration).Assembly);
    }

    [WindowsSqlServerFact]
    public async Task TicketingUpgradePersistsFilestreamContentAndCanRollBackToTheOriginalSchema()
    {
        SqlConnectionStringBuilder server = new(Environment.GetEnvironmentVariable(WindowsSqlServerFact.ConnectionVariable)!)
        {
            InitialCatalog = "master",
            Pooling = false,
        };
        await using SqlConnection master = new(server.ConnectionString);
        await master.OpenAsync();
        Assert.True(await master.ExecuteScalarAsync<int>(
            "SELECT COALESCE(CONVERT(int, SERVERPROPERTY('FilestreamEffectiveLevel')), 0)") > 0,
            "Enable FILESTREAM on the dedicated Windows SQL Server instance used by this test.");
        string? dataPath = await master.ExecuteScalarAsync<string>("SELECT CONVERT(nvarchar(4000), SERVERPROPERTY('InstanceDefaultDataPath'))");
        Assert.False(string.IsNullOrWhiteSpace(dataPath));
        string database = "Aban360UserPoolTest_" + Guid.NewGuid().ToString("N");
        string container = (dataPath!.TrimEnd('\\', '/') + "\\" + database + "_files").Replace("'", "''", StringComparison.Ordinal);

        await master.ExecuteAsync($"CREATE DATABASE [{database}]");
        try
        {
            await master.ExecuteAsync($"ALTER DATABASE [{database}] ADD FILEGROUP [TestFileStream] CONTAINS FILESTREAM");
            await master.ExecuteAsync($"ALTER DATABASE [{database}] ADD FILE (NAME=N'TestFileStreamData', FILENAME=N'{container}') TO FILEGROUP [TestFileStream]");
            SqlConnectionStringBuilder target = new(server.ConnectionString) { InitialCatalog = database };
            await using SqlConnection db = new(target.ConnectionString);
            bool isDefault = await db.ExecuteScalarAsync<bool>(
                "SELECT is_default FROM sys.filegroups WHERE name = N'TestFileStream'");
            if (!isDefault)
                await master.ExecuteAsync($"ALTER DATABASE [{database}] MODIFY FILEGROUP [TestFileStream] DEFAULT");

            ServiceCollection registrations = new();
            registrations.AddLogging();
            registrations.AddFluentMigratorCore().ConfigureRunner(runner => runner.AddSqlServer()
                .WithGlobalConnectionString(target.ConnectionString).ScanIn(typeof(TicketingMigration).Assembly).For.Migrations());
            using ServiceProvider services = registrations.BuildServiceProvider();
            using IServiceScope scope = services.CreateScope();
            IMigrationRunner runner = scope.ServiceProvider.GetRequiredService<IMigrationRunner>();
            runner.MigrateUp(InitialVersion);
            Assert.Null(await db.ExecuteScalarAsync<int?>("SELECT OBJECT_ID(N'UserPool.Ticket', N'U')"));
            Guid userId = Guid.NewGuid();
            await db.ExecuteAsync("""
                INSERT UserPool.[User] (Id, FullName, DisplayName, Username, Password, Mobile, MobileConfirmed,
                    HasTwoStepVerification, ValidFrom, InsertLogInfo, Hash)
                VALUES (@userId, N'Test User', N'Test User', N'fixture-user', N'fixture', '09000000000', 0,
                    0, SYSUTCDATETIME(), N'', N'');
                """, new { userId });

            runner.MigrateUp(TicketingVersion);
            runner.MigrateUp(TicketingVersion);
            Assert.Equal(new[] { "New", "InProgress", "Answered", "Closed" },
                (await db.QueryAsync<string>("SELECT Code FROM UserPool.TicketStatus ORDER BY Id")).ToArray());
            Assert.True(await db.ExecuteScalarAsync<bool>("""
                SELECT is_filestream FROM sys.columns
                WHERE object_id = OBJECT_ID(N'UserPool.TicketAttachment') AND name = N'FileContent'
                """));
            byte[] content = [1, 23, 45, 67, 255];
            long attachmentId = await db.ExecuteScalarAsync<long>("""
                INSERT UserPool.Ticket (TicketNumber, Subject, CreatedByUserId) VALUES (N'TEST-1', N'Test ticket', @userId);
                DECLARE @ticketId bigint = SCOPE_IDENTITY();
                INSERT UserPool.TicketMessage (TicketId, SenderUserId, Body) VALUES (@ticketId, @userId, N'Test message');
                DECLARE @messageId bigint = SCOPE_IDENTITY();
                INSERT UserPool.TicketAttachment (TicketMessageId, OriginalFileName, ContentType, SizeBytes, FileContent)
                OUTPUT INSERTED.Id
                VALUES (@messageId, N'test.bin', N'application/octet-stream', DATALENGTH(@content), @content);
                """, new { userId, content });
            Assert.Equal(content, await db.ExecuteScalarAsync<byte[]>(
                "SELECT FileContent FROM UserPool.TicketAttachment WHERE Id = @attachmentId", new { attachmentId }));

            runner.MigrateDown(InitialVersion);
            Assert.Null(await db.ExecuteScalarAsync<int?>("SELECT OBJECT_ID(N'UserPool.TicketAttachment', N'U')"));
            Assert.Equal(1, await db.ExecuteScalarAsync<int>("SELECT COUNT(*) FROM UserPool.[User] WHERE Id = @userId", new { userId }));
        }
        finally
        {
            await master.ExecuteAsync($"DROP DATABASE [{database}]");
        }
    }
}

public sealed class WindowsSqlServerFact : FactAttribute
{
    public const string ConnectionVariable = "ABAN360_USERPOOL_TEST_SQL";

    public WindowsSqlServerFact()
    {
        if (string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable(ConnectionVariable)))
            Skip = $"Set {ConnectionVariable} to a dedicated Windows SQL Server instance with FILESTREAM.";
    }
}
