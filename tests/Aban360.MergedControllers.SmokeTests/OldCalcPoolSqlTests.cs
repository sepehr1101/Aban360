using System.Text.RegularExpressions;
using Aban360.Common.Exceptions;
using Dapper;
using Microsoft.Data.SqlClient;
using Xunit;

public sealed class OldCalcPoolSqlTests
{
    [OldCalcSqlTheory]
    [InlineData(false)]
    [InlineData(true)]
    public Task ReturnCauseMigrationSetsTheDefaultsAndPreservesValuesOnRerun(bool overrideDefault) =>
        WithDatabases(async (db, database, _) =>
        {
            string path = Path.Combine(AppContext.BaseDirectory, "001_ReturnCause_IsPositiveConsumption.sql");
            string script = await File.ReadAllTextAsync(path);
            string[] batches = Regex.Split(script, @"^[\t ]*GO[\t ]*\r?$", RegexOptions.Multiline | RegexOptions.IgnoreCase);
            Assert.Equal("USE [Db70];", batches[0].Trim());

            db.ChangeDatabase(database);
            try
            {
                await db.ExecuteAsync("""
                    CREATE TABLE dbo.ReturnCause (Id int NOT NULL PRIMARY KEY);
                    INSERT dbo.ReturnCause (Id) VALUES (0), (1), (2), (3), (4), (5), (6), (7);
                    """);

                async Task ApplyMigration()
                {
                    foreach (string batch in batches.Skip(1).Where(batch => !string.IsNullOrWhiteSpace(batch)))
                        await db.ExecuteAsync(batch);
                }

                const string flags = "SELECT IsPositiveConsumption FROM dbo.ReturnCause ORDER BY Id";
                await ApplyMigration();
                bool[] expected = [true, true, true, false, true, false, false, true, true];
                Assert.Equal(expected[..8], (await db.QueryAsync<bool>(flags)).ToArray());
                await db.ExecuteAsync("INSERT dbo.ReturnCause (Id) VALUES (8);");
                if (overrideDefault)
                {
                    await db.ExecuteAsync("UPDATE dbo.ReturnCause SET IsPositiveConsumption = 1 WHERE Id = 3;");
                    expected[3] = true;
                }

                await ApplyMigration();
                Assert.Equal(expected, (await db.QueryAsync<bool>(flags)).ToArray());
            }
            finally
            {
                db.ChangeDatabase("master");
            }
        });

    [OldCalcSqlTheory]
    [InlineData("success")]
    [InlineData("archive-failure")]
    [InlineData("ambiguous")]
    public Task TankerDeletionArchivesOnlyTheSelectedSaleAndRollsBackOnFailure(string scenario) =>
        WithDatabases(async (db, zone, warehouse) =>
        {
            await db.ExecuteAsync($"""
                CREATE TABLE [{zone}].dbo.tanker (
                    town int, radif int, barge int, [date] varchar(10), del bit,
                    date_hasf varchar(10), user_hasf int);
                INSERT [{zone}].dbo.tanker (town, radif, barge, [date], del, user_hasf)
                    VALUES (131302, 42005, 81735, '1405/08/03', 0, 0),
                           (131302, 42005, 81736, '1405/08/03', 0, 0);
                CREATE TABLE [{zone}].dbo.vosolab (
                    town int, radif int, date_bes varchar(10), pay_date varchar(10), sh_pard bigint, sh_ghabs bigint);
                INSERT [{zone}].dbo.vosolab VALUES (131302, 42005, '1405/08/03', '1405/08/04', 10002, 1234567890123);

                CREATE TABLE [{zone}].dbo.bed_bes (
                    id int PRIMARY KEY, town int, radif int, barge int, date_bed varchar(10) COLLATE Latin1_General_100_CI_AS,
                    pri_date varchar(10), today_date varchar(10), pri_no int, today_no int,
                    masraf int, ab_baha bigint, fas_baha bigint, baha bigint,
                    sh_ghabs1 varchar(20) COLLATE Latin1_General_100_CI_AS,
                    sh_pard1 varchar(20) COLLATE Latin1_General_100_CI_AS, cod_enshab int, type char(1));
                INSERT [{zone}].dbo.bed_bes VALUES
                    (1, 131302, 42005, 81735, '1405/08/03', '1405/08/01', '1405/08/03', 10, 11, 1, 123450, 0, 123450, '1234567890123', '10001', 19, '2'),
                    (2, 131302, 42005, 81736, '1405/08/03', '1405/08/01', '1405/08/03', 10, 11, 1, 654321, 0, 654321, '1234567890123', '10002', 19, '1');
                SELECT TOP (0) town, radif, barge, date_bed, pri_date, today_date, pri_no, today_no,
                    masraf, ab_baha, fas_baha, baha, sh_ghabs1, sh_pard1,
                    CAST(NULL AS varchar(10)) AS [date], CAST(NULL AS int) AS [operator]
                    INTO [{zone}].dbo.Hbedbes FROM [{zone}].dbo.bed_bes;

                CREATE TABLE [{warehouse}].dbo.Bills (
                    ZoneId int, CustomerNumber int, RegisterDay varchar(10) COLLATE Latin1_General_100_CS_AS,
                    UsageId int, TypeCode int, BillId varchar(20) COLLATE Latin1_General_100_CS_AS,
                    PayId varchar(20) COLLATE Latin1_General_100_CS_AS);
                INSERT [{warehouse}].dbo.Bills VALUES
                    (131302, 42005, '1405/08/03', 19, 1, '1234567890123', '10001'),
                    (131302, 42005, '1405/08/03', 19, 1, '1234567890123', '10002');
                """);

            if (scenario == "archive-failure")
                await db.ExecuteAsync($"ALTER TABLE [{zone}].dbo.Hbedbes ADD CHECK (baha <> 123450);");
            if (scenario == "ambiguous")
                await db.ExecuteAsync($"""
                    INSERT [{zone}].dbo.bed_bes VALUES
                        (3, 131302, 42005, 81735, '1405/08/03', '1405/08/01', '1405/08/03', 10, 11, 1, 123450, 0, 123450, '1234567890123', '10001', 19, '1');
                    """);

            AuxiliarySqlState state = new();
            UseSqlTransaction(state.Report, db, zone, warehouse, sql =>
                sql.Contains("[131302].dbo.tanker", StringComparison.OrdinalIgnoreCase) ||
                sql.Contains("[CustomerWarehouse].dbo.Bills", StringComparison.OrdinalIgnoreCase) ||
                sql.Contains("[131302].dbo.Hbedbes", StringComparison.OrdinalIgnoreCase));

            if (scenario == "success")
                await TankerDeletionTests.Delete(state);
            else if (scenario == "archive-failure")
                Assert.Equal(547, (await Assert.ThrowsAsync<SqlException>(() => TankerDeletionTests.Delete(state))).Number);
            else
                await Assert.ThrowsAsync<ReadingException>(() => TankerDeletionTests.Delete(state));

            bool committed = scenario == "success";
            Assert.Equal(committed, state.Report.Committed);
            Assert.True(state.Report.TransactionDisposed);
            int[] bedBesIds = scenario switch { "success" => [2], "ambiguous" => [1, 2, 3], _ => [1, 2] };
            Assert.Equal(bedBesIds, (await db.QueryAsync<int>($"SELECT id FROM [{zone}].dbo.bed_bes ORDER BY id")).ToArray());
            Assert.Equal(committed ? ["10002"] : new[] { "10001", "10002" },
                (await db.QueryAsync<string>($"SELECT PayId FROM [{warehouse}].dbo.Bills ORDER BY PayId")).ToArray());
            Assert.Equal(committed ? [true, false] : new[] { false, false },
                (await db.QueryAsync<bool>($"SELECT del FROM [{zone}].dbo.tanker ORDER BY barge")).ToArray());
            (int Barge, long Baha, string PayId)[] history = (await db.QueryAsync<(int, long, string)>(
                $"SELECT barge, baha, sh_pard1 FROM [{zone}].dbo.Hbedbes")).ToArray();
            if (committed)
                Assert.Equal((81735, 123450L, "10001"), Assert.Single(history));
            else
                Assert.Empty(history);
        });

    [OldCalcSqlTheory]
    [InlineData("confirm", false, -123450)]
    [InlineData("remove-return", false, 123450)]
    [InlineData("confirm", true, 0)]
    [InlineData("remove-return", true, 0)]
    public Task ReturnHandlersUpdateBothBalancesAndRollBackIfTheRegionalWriteFails(string operation, bool failRegional, int expectedDelta) =>
        WithDatabases(async (db, zone, warehouse) =>
        {
            await db.ExecuteAsync($"""
                CREATE TABLE [{zone}].dbo.members (
                    town int, radif int, bed_bes bigint, n_ab int, n_faz int, G_inst_fas varchar(10));
                INSERT [{zone}].dbo.members VALUES
                    (131302, 42, 500000, 1, 0, '1330/01/01'), (131302, 43, 777, 1, 0, '1330/01/01');
                CREATE TABLE [{warehouse}].dbo.WaterDebt (BillId varchar(20) PRIMARY KEY, Debt bigint);
                INSERT [{warehouse}].dbo.WaterDebt VALUES (' 1234567890123', 700000), ('other', 999);
                """);
            if (failRegional)
                await db.ExecuteAsync($"ALTER TABLE [{zone}].dbo.members ADD CHECK (radif <> 42 OR bed_bes = 500000);");

            AuxiliarySqlState state = BillBalanceTransactionTests.CreateState();
            UseSqlTransaction(state.Report, db, zone, warehouse, sql =>
                sql.Contains("CustomerWarehouse.dbo.WaterDebt", StringComparison.OrdinalIgnoreCase) ||
                sql.TrimStart().StartsWith("Update [131302].dbo.members", StringComparison.OrdinalIgnoreCase));

            if (failRegional)
                Assert.Equal(547, (await Assert.ThrowsAsync<SqlException>(() => BillBalanceTransactionTests.Execute(state, operation))).Number);
            else
                await BillBalanceTransactionTests.Execute(state, operation);

            Assert.Equal(!failRegional, state.Report.Committed);
            Assert.True(state.Report.TransactionDisposed);
            Assert.Equal(new[] { 500000L + expectedDelta, 777 },
                (await db.QueryAsync<long>($"SELECT bed_bes FROM [{zone}].dbo.members ORDER BY radif")).ToArray());
            Assert.Equal(new[] { 700000L + expectedDelta, 999 },
                (await db.QueryAsync<long>($"SELECT Debt FROM [{warehouse}].dbo.WaterDebt ORDER BY TRIM(BillId)")).ToArray());
        });

    private static void UseSqlTransaction(SqlRecording recording, SqlConnection db, string zone, string warehouse, Func<string, bool> sendToSql)
    {
        SqlTransaction? transaction = null;
        recording.Observer = eventName =>
        {
            switch (eventName)
            {
                case "Begin": transaction = db.BeginTransaction(recording.Isolation); break;
                case "Commit": transaction!.Commit(); break;
                case "DisposeTransaction": transaction!.Dispose(); break;
            }
        };
        recording.ExecuteSql = async (sql, parameters, scalar) =>
        {
            if (!sendToSql(sql))
                return null;
            // Only database names are redirected. The handler supplies the SQL, parameters and transaction boundaries.
            string command = sql.Replace("[131302]", $"[{zone}]", StringComparison.Ordinal)
                .Replace("[CustomerWarehouse]", $"[{warehouse}]", StringComparison.Ordinal)
                .Replace("CustomerWarehouse.dbo.", $"[{warehouse}].dbo.", StringComparison.Ordinal);
            DynamicParameters sqlParameters = new(parameters);
            return scalar
                ? await db.ExecuteScalarAsync<int>(command, sqlParameters, transaction)
                : await db.ExecuteAsync(command, sqlParameters, transaction);
        };
    }

    private static async Task WithDatabases(Func<SqlConnection, string, string, Task> test)
    {
        SqlConnectionStringBuilder server = new(Environment.GetEnvironmentVariable(OldCalcSqlTheoryAttribute.ConnectionVariable)!)
        {
            InitialCatalog = "master",
            Pooling = false,
        };
        await using SqlConnection db = new(server.ConnectionString);
        await db.OpenAsync();
        string prefix = "Aban360OldCalcTest_" + Guid.NewGuid().ToString("N");
        string zone = prefix + "_Zone";
        string warehouse = prefix + "_Warehouse";
        try
        {
            await db.ExecuteAsync($"CREATE DATABASE [{zone}]");
            await db.ExecuteAsync($"CREATE DATABASE [{warehouse}]");
            await test(db, zone, warehouse);
        }
        finally
        {
            try { await db.ExecuteAsync($"DROP DATABASE IF EXISTS [{warehouse}]"); }
            finally { await db.ExecuteAsync($"DROP DATABASE IF EXISTS [{zone}]"); }
        }
    }
}

public sealed class OldCalcSqlTheoryAttribute : TheoryAttribute
{
    public const string ConnectionVariable = "ABAN360_OLDCALC_TEST_SQL";

    public OldCalcSqlTheoryAttribute()
    {
        if (string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable(ConnectionVariable)))
            Skip = $"Set {ConnectionVariable} to a SQL Server available for creating temporary test databases.";
    }
}
