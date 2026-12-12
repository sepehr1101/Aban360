using System.Data;
using System.Text.RegularExpressions;
using Aban360.OldCalcPool.Domain.Features.Processing.Dto.Commands;
using Aban360.OldCalcPool.Domain.Features.Processing.Dto.Queries.Output;
using Aban360.OldCalcPool.Persistence.Features.Processing.Commands.Implementations;
using Dapper;
using Microsoft.Data.SqlClient;
using Xunit;

public sealed class BillWarehouseInsertColumnTests
{
    [Theory]
    [InlineData("issue")]
    [InlineData("return")]
    [InlineData("restore")]
    public async Task WarehouseInsertExplicitlyMapsEveryExistingProjection(string operation)
    {
        (string sql, _, bool sameTransaction) = await CaptureAsync(operation);
        Assert.True(sameTransaction);
        Match insert = Regex.Match(sql,
            @"insert into \[CustomerWarehouse\]\.dbo\.Bills\s*\((?<columns>[^)]+)\)\s*select\s+(?<projection>.*?)\r?\n\s+from\b",
            RegexOptions.IgnoreCase | RegexOptions.Singleline);
        Assert.True(insert.Success, "Warehouse INSERT must explicitly name its destination columns.");

        string[] columns = insert.Groups["columns"].Value.Split(',', StringSplitOptions.TrimEntries);
        // The existing projections have exactly one expression per line, including IIF expressions.
        string[] expressions = insert.Groups["projection"].Value.Split('\n', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries)
            .Select(expression => expression.TrimEnd(',')).ToArray();

        // The named bulk-copy mapping provides an independent reference for the shared Bills columns.
        List<string> expected = GetExpectedColumns(operation);

        Assert.Equal(expected, columns);
        Assert.Equal(operation == "restore" ? 89 : 93, columns.Length);
        Assert.Equal(columns.Length, expressions.Length);
        Assert.Equal(columns.Length, columns.Distinct(StringComparer.OrdinalIgnoreCase).Count());

        Dictionary<string, string> mapping = columns.Zip(expressions).ToDictionary(pair => pair.First, pair => pair.Second);
        Assert.Equal("b.town ZoneId", mapping["ZoneId"]);
        Assert.Equal("b.radif CustomerNumber", mapping["CustomerNumber"]);
        Assert.Equal("b.noe_va", mapping["BranchTypeId"]);
        if (operation == "return")
        {
            Assert.Equal("rc.Id", mapping["ReturnCauseId"]);
            Assert.Equal("rc.Title", mapping["ReturnCauseTitle"]);
            Assert.EndsWith("*baha SumItems", mapping["SumItems"]);
            Assert.All(Enumerable.Range(1, 18), index => Assert.Equal("0", mapping[$"ItemOff{index}"]));
        }
        else
        {
            Assert.Equal("NULL ReturnCauseId", mapping["ReturnCauseId"]);
            Assert.Equal("NULL", mapping["ReturnCauseTitle"]);
            Assert.Equal("b.baha SumItems", mapping["SumItems"]);
            Assert.Equal("b.pard Payable", mapping["Payable"]);
            Assert.Equal(operation == "issue" ? "@JavaniDiscount ItemOff10" : "0", mapping["ItemOff10"]);
            Assert.Equal(operation == "issue" ? "@AvarezDiscount ItemOff18" : "0 ItemOff18", mapping["ItemOff18"]);
        }
    }

    [OldCalcSqlTheory]
    [InlineData("issue")]
    [InlineData("return")]
    [InlineData("restore")]
    public async Task WarehouseInsertPreservesEveryValueAfterAddingAnOptionalColumn(string operation)
    {
        SqlConnectionStringBuilder server = new(Environment.GetEnvironmentVariable(OldCalcSqlTheoryAttribute.ConnectionVariable)!)
        {
            InitialCatalog = "master",
            Pooling = false
        };
        await using SqlConnection db = new(server.ConnectionString);
        await db.OpenAsync();
        string database = "Aban360BillInsertTest_" + Guid.NewGuid().ToString("N");
        try
        {
            await db.ExecuteAsync($"CREATE DATABASE [{database}]");
            db.ChangeDatabase(database);
            await SeedSourcesAsync(db);

            List<string> columns = GetExpectedColumns(operation);
            using DataTable bulkMapping = GetBulkMapping();
            string definitions = string.Join(", ", columns.Select(column =>
                $"[{column}] {GetSqlType(bulkMapping.Columns[column]?.DataType ?? typeof(int))} NULL"));
            await db.ExecuteAsync($"CREATE TABLE dbo.Bills (Id int IDENTITY PRIMARY KEY, {definitions})");

            (string sql, Dictionary<string, object> parameters, _) = await CaptureAsync(operation);
            // Redirect every source and destination to exclusively owned fixture tables; keep the query logic unchanged.
            string command = sql.Replace("[131302]", $"[{database}]", StringComparison.Ordinal)
                .Replace("[CustomerWarehouse]", $"[{database}]", StringComparison.Ordinal)
                .Replace("CustomerWarehouse.dbo.", $"[{database}].dbo.", StringComparison.Ordinal)
                .Replace("AbAndFazelab.dbo.", $"[{database}].dbo.", StringComparison.Ordinal)
                .Replace("[Db70]", $"[{database}]", StringComparison.Ordinal)
                .Replace("Db70.dbo.", $"[{database}].dbo.", StringComparison.Ordinal);

            // Execute the pre-change positional INSERT against its original projection-sized schema.
            string legacy = Regex.Replace(command,
                @"(insert into \[[^\]]+\]\.dbo\.Bills)\s*\([^)]+\)(\s*select)", "$1$2",
                RegexOptions.IgnoreCase);
            Assert.NotEqual(command, legacy);
            Assert.Equal(1, await db.ExecuteAsync(legacy, new DynamicParameters(parameters)));

            // New column exists only inside the disposable test database, never in production.
            if (operation == "restore")
                await db.ExecuteAsync("ALTER TABLE dbo.Bills ADD OldDbDel bit NULL, OldDbSerial int NULL, SewageV int NULL, HouseholdCount int NULL");
            await db.ExecuteAsync("ALTER TABLE dbo.Bills ADD FutureOptionalColumn int NULL");
            Assert.Equal(1, await db.ExecuteAsync(command, new DynamicParameters(parameters)));

            string projection = string.Join(", ", columns.Select(column => $"[{column}]"));
            using DataTable result = new();
            using IDataReader reader = await db.ExecuteReaderAsync($"SELECT {projection}, FutureOptionalColumn FROM dbo.Bills ORDER BY Id");
            result.Load(reader);
            Assert.Equal(2, result.Rows.Count);
            Assert.Equal(result.Rows[0].ItemArray, result.Rows[1].ItemArray);
            Assert.Equal(42m, Convert.ToDecimal(result.Rows[1]["CustomerNumber"]));
            Assert.Equal(operation == "return" ? -123450L : 123450L, Convert.ToInt64(result.Rows[1]["SumItems"]));
            Assert.Equal(operation == "return" ? 5 : 1, Convert.ToInt32(result.Rows[1]["TypeCode"]));
            Assert.Equal(operation == "return" ? 7 : (object)DBNull.Value, result.Rows[1]["ReturnCauseId"]);
            if (operation == "return")
                Assert.Equal("Return cause", result.Rows[1]["ReturnCauseTitle"]);
            Assert.Equal(DBNull.Value, result.Rows[1]["FutureOptionalColumn"]);
        }
        finally
        {
            db.ChangeDatabase("master");
            await db.ExecuteAsync($"DROP DATABASE IF EXISTS [{database}]");
        }
    }

    private static string GetSqlType(Type type) =>
        type == typeof(string) ? "nvarchar(200)" :
        type == typeof(DateTime) ? "datetime2" :
        type == typeof(decimal) ? "decimal(18,4)" :
        type == typeof(long) ? "bigint" :
        type == typeof(float) ? "real" :
        type == typeof(bool) ? "bit" : "int";

    private static DataTable GetBulkMapping()
    {
        SqlRecording recording = new();
        using RecordingConnection connection = recording.Connection;
        connection.Open();
        using IDbTransaction transaction = connection.BeginTransaction();
        return new BillCommandService(connection, transaction).ToDataTable(Array.Empty<BillInsertDto>());
    }

    private static List<string> GetExpectedColumns(string operation)
    {
        using DataTable bulkMapping = GetBulkMapping();
        List<string> expected = bulkMapping.Columns.Cast<DataColumn>().Select(column => column.ColumnName).ToList();
        if (operation == "restore")
            expected.RemoveRange(expected.IndexOf("SewageV"), 2);
        else
            expected.InsertRange(expected.IndexOf("SewageV"), ["OldDbDel", "OldDbSerial"]);
        return expected;
    }

    private static async Task<(string Sql, Dictionary<string, object> Parameters, bool SameTransaction)> CaptureAsync(string operation)
    {
        SqlRecording recording = new();
        using RecordingConnection connection = recording.Connection;
        connection.Open();
        using IDbTransaction transaction = connection.BeginTransaction();
        BillCommandService bills = new(connection, transaction);
        switch (operation)
        {
            case "issue":
                await bills.InsertByBedBesId(new BillByBedBedIdInsertDto(131302, 42, 1, 17)
                {
                    IsNewBillIssue = true, JavaniDiscount = 8, AvarezDiscount = 7
                }, "131302");
                break;
            case "return":
                await bills.InsertReturnByRepair(17, "131302");
                break;
            case "restore":
                RemoveBillCommandService removed = new(connection, transaction);
                await removed.InsertByBedBesId(new ZoneIdAndCustomerNumberOutputDto(131302, 42), 17, "131302");
                break;
            default:
                throw new ArgumentOutOfRangeException(nameof(operation));
        }
        return Assert.Single(recording.Commands);
    }

    private static async Task SeedSourcesAsync(SqlConnection db)
    {
        await db.ExecuteAsync("""
            SELECT 17 Id, 131302 town, 42 radif, '1234567890123' sh_ghabs1,
                '123456' eshtrak, 10 pri_no, 19 today_no, '1405/09/01' pri_date,
                '1405/09/10' today_date, '1405/09/11' date_bed, 1 cod_enshab, 2 group1,
                1 noe_va, 3 enshab, 4 fix_mas, 5 tedad_mas, 6 tedad_tej, 7 tedad_vahd,
                8 Khali_s, 9 masraf, 10 modat, 27 rate, '1405/09/20' mohlat, 150000 jam,
                123450 baha, 101 ab_baha, 102 fas_baha, 103 abon_ab, 104 abon_fas,
                105 shahrdari, 106 ab_10, 107 ab_20, 108 jarime, 109 zabresani, 110 zarib_d,
                111 zaribfasl, 112 ztadil, 113 TAB_ABN_A, 114 TAB_ABN_F, 115 TABS_FA,
                116 bodjeh, 117 C200, 118 Avarez, 150000 pard, 55 kasr_ha, 12 mamor,
                '100001' sh_pard1, 1 cod_vas, '2' ghabs, 200 barge, 6 type, 7 elat
            INTO dbo.bed_bes;
            SELECT * INTO dbo.REPAIR FROM dbo.bed_bes;
            SELECT 131302 town, 42 radif, '1234567890123' bill_id, 1 sif_1, 2 sif_2,
                3 sif_3, 4 sif_4, 5 sif_5, 6 sif_6, 7 sif_7, 8 sif_8, 4 fix_mas,
                8 Khali_s, '100' VillageId, 'Village' VillageName INTO dbo.members;
            SELECT 131302 town, 42 radif, '1405/09/11' date_bed, 200 barge, 0 del,
                17 Id_bedbes, 11 ab_baha, 12 fas_baha, 13 abon_ab, 14 abon_fas,
                15 shahrdari, 16 ab_10, 21 zaribfasl, 23 TAB_ABN_A, 24 TAB_ABN_F, 26 bodjeh
            INTO dbo.kasr_ha;
            SELECT 131302 C0, 'Zone' C2 INTO dbo.T51;
            SELECT 1 C0, 'Branch' C1 INTO dbo.T7;
            SELECT 1 C9, CAST('Usage' AS nvarchar(50)) C1 INTO dbo.T41;
            INSERT dbo.T41 VALUES (2, 'Usage group');
            SELECT 3 C0, 'Diameter' C2 INTO dbo.T5;
            SELECT 1 MoshtarakinId, 'Counter' Title INTO dbo.CounterVaziat;
            SELECT 1 Id, 'Bill' Title INTO dbo.BillType;
            SELECT 7 Id, 'Return cause' Title INTO dbo.BillReturnCause;
            """);
        await db.ExecuteAsync("CREATE FUNCTION dbo.PersianToMiladi (@date varchar(10)) RETURNS date AS BEGIN RETURN CONVERT(date, '2026-12-01'); END;");
    }
}
