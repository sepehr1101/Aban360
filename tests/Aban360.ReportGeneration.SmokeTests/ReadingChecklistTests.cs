using System.Reflection;
using Aban360.ReportPool.Domain.Features.BuiltIns.WaterTransactions.Outputs;
using Aban360.ReportPool.Persistence.Features.BuiltIns.WaterTransactions.Contracts;
using Dapper;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.Configuration;
using Xunit;

public sealed class ReadingChecklistTests
{
    [Fact]
    public void ChecklistPartitionsByClientBillIdAndKeepsLatestBillOrdering()
    {
        string query = GetQuery();
        Assert.Contains("ROW_NUMBER() OVER (PARTITION BY c.BillId ORDER BY b.RegisterDay DESC)", query);
        Assert.DoesNotContain("PARTITION BY b.BillId", query);
        Assert.Contains("on b.BillId=c.BillId", query);
        Assert.Contains("WHERE RN=1", query);
        Assert.Contains("b.CounterStateCode NOT IN(4,7,8)", query);
        Assert.Contains("c.ToDayJalali IS NULL", query);
        Assert.Contains("c.DeletionStateId NOT IN (1,2)", query);
    }

    [ReadingChecklistSqlFact]
    public async Task ChecklistIncludesEveryUnbilledClientAndPreservesLatestValidBill()
    {
        await using SqlConnection connection = new(Environment.GetEnvironmentVariable(ReadingChecklistSqlFactAttribute.ConnectionVariable)!);
        await connection.OpenAsync();
        await connection.ExecuteAsync("""
            CREATE TABLE #ChecklistClients (
                BillId varchar(20), ZoneId int, FirstName nvarchar(20), SureName nvarchar(20),
                DomesticCount int, OtherCount int, UsageTitle nvarchar(20), WaterDiameterTitle nvarchar(20),
                DeletionStateTitle nvarchar(20), MobileNo varchar(20), Address nvarchar(20),
                ReadingNumber varchar(20), ToDayJalali varchar(10), DeletionStateId int
            );
            CREATE TABLE #ChecklistBills (
                BillId varchar(20), ZoneTitle nvarchar(20), PreviousDay varchar(10), NextNumber int,
                CounterStateCode int, CounterStateTitle nvarchar(20), CustomerNumber int, RegisterDay varchar(10)
            );
            INSERT INTO #ChecklistClients (BillId, ZoneId, DomesticCount, OtherCount, ReadingNumber, ToDayJalali, DeletionStateId) VALUES
                ('101', 1, 1, 0, '101', NULL, 0), ('102', 1, 1, 0, '102', NULL, 0),
                ('103', 1, 1, 0, '103', NULL, 0), ('104', 1, 1, 0, '104', NULL, 0),
                ('105', 1, 1, 0, '105', NULL, 1), ('106', 2, 1, 0, '106', NULL, 0),
                ('107', 1, 1, 0, '107', '1405/01/01', 0);
            INSERT INTO #ChecklistBills VALUES
                ('101', N'Zone', '1405/01/01', 10, 0, N'Normal', 1, '1405/02/01'),
                ('101', N'Zone', '1405/02/01', 20, 0, N'Normal', 1, '1405/03/01'),
                ('101', N'Zone', '1405/03/01', 99, 4, N'Invalid', 1, '1405/04/01'),
                ('104', N'Zone', '1405/01/01', 40, 0, N'Normal', 4, '1405/02/01');
            """);

        // Keep the production SQL intact except for the database and table names, using session-local fixture tables.
        string query = GetQuery().Replace("Use CustomerWarehouse", "", StringComparison.OrdinalIgnoreCase)
            .Replace("[CustomerWarehouse].dbo.Clients", "#ChecklistClients")
            .Replace("[CustomerWarehouse].dbo.Bills", "#ChecklistBills");
        IEnumerable<ReadingChecklistDataOutputDto> rows = await connection.QueryAsync<ReadingChecklistDataOutputDto>(query,
            new { ZoneId = 1, FromReadingNumber = "100", ToReadingNumber = "107", IsShowLastNumber = true });
        Dictionary<string, ReadingChecklistDataOutputDto> byBillId = rows.ToDictionary(row => row.BillId!);
        Assert.Equal(new[] { "101", "102", "103", "104" }, byBillId.Keys.OrderBy(id => id));
        Assert.Equal(20, byBillId["101"].PreviousNumber);
        Assert.Equal("1405/02/01", byBillId["101"].PreviousDateJalali);
        Assert.Equal(40, byBillId["104"].PreviousNumber);
        Assert.Null(byBillId["102"].PreviousDateJalali);
        Assert.Null(byBillId["103"].PreviousDateJalali);
    }

    private static string GetQuery()
    {
        Type type = typeof(IReadingChecklistQueryService).Assembly.GetTypes().Single(candidate =>
            candidate.Name == "ReadingChecklistQueryService" && typeof(IReadingChecklistQueryService).IsAssignableFrom(candidate));
        object service = Activator.CreateInstance(type, new ConfigurationBuilder().Build())!;
        return (string)type.GetMethod("GetReadingChecklistQuery", BindingFlags.Instance | BindingFlags.NonPublic)!
            .Invoke(service, null)!;
    }
}

public sealed class ReadingChecklistSqlFactAttribute : FactAttribute
{
    public const string ConnectionVariable = "ABAN360_OLDCALC_TEST_SQL";

    public ReadingChecklistSqlFactAttribute()
    {
        if (string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable(ConnectionVariable)))
            Skip = $"Set {ConnectionVariable} to a SQL Server available for session-local test tables.";
    }
}
