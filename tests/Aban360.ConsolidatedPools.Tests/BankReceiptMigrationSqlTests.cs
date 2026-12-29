using Aban360.PaymentPool.Persistence.Migrations;
using Dapper;
using FluentMigrator.Runner;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

public sealed class BankReceiptMigrationSqlTests
{
    [BankReceiptSqlTheory]
    [InlineData(false, false)]
    [InlineData(false, true)]
    [InlineData(true, false)]
    [InlineData(true, true)]
    public async Task LegacyFileHashUniquenessIsReplacedWithActiveOnlyUniqueness(bool useAtlasScript, bool legacyUsesConstraint)
    {
        string database = "Aban360BankReceiptTest_" + Guid.NewGuid().ToString("N");
        SqlConnectionStringBuilder server = new(Environment.GetEnvironmentVariable(BankReceiptSqlTheoryAttribute.ConnectionVariable)!)
        {
            InitialCatalog = "master",
            Pooling = false,
        };
        await using SqlConnection master = new(server.ConnectionString);
        await master.OpenAsync();
        await master.ExecuteAsync($"CREATE DATABASE [{database}];");
        try
        {
            SqlConnectionStringBuilder target = new(server.ConnectionString) { InitialCatalog = database };
            await using SqlConnection db = new(target.ConnectionString);
            ServiceCollection services = new();
            services.AddLogging();
            services.AddFluentMigratorCore().ConfigureRunner(runner => runner.AddSqlServer()
                .WithGlobalConnectionString(target.ConnectionString).ScanIn(typeof(BankReceiptDeletionDesign).Assembly).For.Migrations());
            await using ServiceProvider provider = services.BuildServiceProvider();
            await using AsyncServiceScope scope = provider.CreateAsyncScope();
            IMigrationRunner runner = scope.ServiceProvider.GetRequiredService<IMigrationRunner>();
            runner.MigrateUp(1405080201);

            if (legacyUsesConstraint)
                await db.ExecuteAsync("""
                    DROP INDEX IX_BankReceiptImport_FileHash ON PaymentPool.BankReceiptImport;
                    ALTER TABLE PaymentPool.BankReceiptImport ADD CONSTRAINT UQ_BankReceiptImport_FileHash UNIQUE (FileHash);
                    """);

            await db.ExecuteAsync("""
                INSERT PaymentPool.BankReceiptImport (Id, UserId, FileHash, Status, Version, Payload)
                VALUES (NEWID(), NEWID(), 'same-hash', 0, 0, N'{"BankId":7,"CreatedAt":"2026-01-02T03:04:05"}');
                """);
            if (useAtlasScript)
            {
                string path = Path.Combine(AppContext.BaseDirectory, "Atlas", "002_BankReceipt_Atlas.sql");
                string script = await File.ReadAllTextAsync(path);
                const string databaseGuard = "IF DB_NAME() <> N'Atlas'";
                Assert.Contains(databaseGuard, script);
                script = script.Replace(databaseGuard, $"IF DB_NAME() <> N'{database}'", StringComparison.Ordinal);
                await db.ExecuteAsync(script);
                await db.ExecuteAsync(script);
            }
            else
            {
                runner.MigrateUp(1405080202);
            }

            Assert.Equal(7, await db.ExecuteScalarAsync<int>("SELECT BankId FROM PaymentPool.BankReceiptImport WHERE FileHash = 'same-hash';"));
            const string upload = """
                INSERT PaymentPool.BankReceiptImport (Id, UserId, FileHash, Status, Version, Payload, BankId, UploadedAt)
                VALUES (NEWID(), NEWID(), 'same-hash', 0, 0, N'{}', 7, SYSUTCDATETIME());
                """;
            await db.ExecuteAsync("UPDATE PaymentPool.BankReceiptImport SET IsDeleted = 1 WHERE FileHash = 'same-hash';");
            await db.ExecuteAsync(upload);
            SqlException duplicate = await Assert.ThrowsAsync<SqlException>(() => db.ExecuteAsync(upload));
            Assert.Equal(2601, duplicate.Number);
            Assert.Equal(2, await db.ExecuteScalarAsync<int>("SELECT COUNT(*) FROM PaymentPool.BankReceiptImport WHERE FileHash = 'same-hash';"));

            // A real rejected file is present before upgrading the index.
            await db.ExecuteAsync("UPDATE PaymentPool.BankReceiptImport SET Status=4 WHERE FileHash='same-hash' AND IsDeleted=0;");
            if (useAtlasScript)
            {
                string path = Path.Combine(AppContext.BaseDirectory, "Atlas", "006_BankReceipt_RejectedRetry.sql");
                string script = (await File.ReadAllTextAsync(path)).Replace("IF DB_NAME() <> N'Atlas'", $"IF DB_NAME() <> N'{database}'", StringComparison.Ordinal);
                await db.ExecuteAsync(script);
                await db.ExecuteAsync(script);
            }
            else
            {
                runner.MigrateUp(1405080203);
            }

            await AssertRejectedRetryRules(db);
        }
        finally
        {
            await master.ExecuteAsync($"DROP DATABASE [{database}];");
        }
    }

    private static async Task AssertRejectedRetryRules(SqlConnection db)
    {
        const string upload = """
            INSERT PaymentPool.BankReceiptImport (Id, UserId, FileHash, Status, Version, Payload, BankId, UploadedAt)
            VALUES (NEWID(), NEWID(), 'same-hash', 0, 0, N'{}', 7, SYSUTCDATETIME());
            """;
        Assert.Equal(1, await db.ExecuteScalarAsync<int>("SELECT COUNT(*) FROM PaymentPool.BankReceiptImport WHERE FileHash='same-hash' AND Status=4 AND IsDeleted=0;"));
        await db.ExecuteAsync(upload);
        foreach (int status in new[] { 0, 1, 2, 3 })
        {
            await db.ExecuteAsync("UPDATE PaymentPool.BankReceiptImport SET Status=@status WHERE FileHash='same-hash' AND IsDeleted=0 AND Status<>4;", new { status });
            SqlException duplicate = await Assert.ThrowsAsync<SqlException>(() => db.ExecuteAsync(upload));
            Assert.Equal(2601, duplicate.Number);
        }

        // The rejected history is not deleted or overwritten, and a second rejected attempt can be retried.
        await db.ExecuteAsync("UPDATE PaymentPool.BankReceiptImport SET IsDeleted=1 WHERE FileHash='same-hash' AND IsDeleted=0 AND Status=3;");
        await db.ExecuteAsync(upload);
        await db.ExecuteAsync("UPDATE PaymentPool.BankReceiptImport SET Status=4 WHERE FileHash='same-hash' AND IsDeleted=0 AND Status=0;");
        await db.ExecuteAsync(upload);
        Assert.Equal(2, await db.ExecuteScalarAsync<int>("SELECT COUNT(*) FROM PaymentPool.BankReceiptImport WHERE FileHash='same-hash' AND Status=4 AND IsDeleted=0;"));
        Assert.Equal(1, await db.ExecuteScalarAsync<int>("SELECT COUNT(*) FROM PaymentPool.BankReceiptImport WHERE FileHash='same-hash' AND Status=0 AND IsDeleted=0;"));

        SqlException duplicateAfterRetry = await Assert.ThrowsAsync<SqlException>(() => db.ExecuteAsync(upload));
        Assert.Equal(2601, duplicateAfterRetry.Number);
    }
}

public sealed class BankReceiptSqlTheoryAttribute : TheoryAttribute
{
    public const string ConnectionVariable = "ABAN360_BANKRECEIPT_TEST_SQL";

    public BankReceiptSqlTheoryAttribute()
    {
        if (string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable(ConnectionVariable)))
            Skip = $"Set {ConnectionVariable} to a SQL Server available for creating temporary test databases.";
    }
}
