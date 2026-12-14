using System.Reflection;
using Aban360.OldCalcPools.Domain.Features.WaterReturn.Dto.Queries;
using Aban360.OldCalcPools.Persistence.Features.WaterReturn.Queries.Contracts;
using Dapper;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.Configuration;
using Xunit;

public sealed class BurstPipeRepairHistoryTests
{
    [Fact]
    public void HistoryQueryExcludesPositiveModificationsWithoutChangingExistingFilters()
    {
        string sql = GetQuery();
        Assert.Contains("NOT (ISNULL([type], 0) = 4 AND elat = 1)", sql);
        Assert.Contains("elat=@returnCauseId", sql);
        Assert.Contains("serial<>7", sql);
        Assert.Contains("town=@zoneId", sql);
        Assert.Contains("radif=@customerNumber", sql);
        Assert.Contains("date_bed BETWEEN @fromDateJalali AND @toDateJalali", sql);
    }

    [OldCalcSqlTheory]
    [InlineData(4, 1, 1, 131302, 42, "1404/01/01", false)] // Positive modification
    [InlineData(3, 1, 1, 131302, 42, "1404/01/01", true)] // Manual return
    [InlineData(5, 1, 1, 131302, 42, "1404/01/01", true)] // System return
    [InlineData(null, 1, 1, 131302, 42, "1404/01/01", true)] // Legacy row
    [InlineData(5, 2, 1, 131302, 42, "1404/01/01", false)] // Different cause
    [InlineData(5, 1, 7, 131302, 42, "1404/01/01", false)] // Existing serial exclusion
    [InlineData(5, 1, 1, 131303, 42, "1404/01/01", false)] // Different zone
    [InlineData(5, 1, 1, 131302, 43, "1404/01/01", false)] // Different customer
    [InlineData(5, 1, 1, 131302, 42, "1400/12/29", false)] // Outside date range
    [InlineData(5, 1, 1, 131302, 42, "1401/01/01", true)] // Inclusive lower bound
    [InlineData(5, 1, 1, 131302, 42, "1405/01/01", true)] // Inclusive upper bound
    public async Task OnlyMatchingReturnHistoryIsFound(int? type, int cause, int serial, int town,
        int radif, string date, bool expected)
    {
        await using SqlConnection db = new(Environment.GetEnvironmentVariable(OldCalcSqlTheoryAttribute.ConnectionVariable)!);
        await db.OpenAsync();
        await db.ExecuteAsync("""
            CREATE TABLE #Repair (town int, radif int, elat int, [type] int NULL,
                serial int, date_bed char(10), pard bigint);
            INSERT #Repair VALUES (@town, @radif, @cause, @type, @serial, @date, 100);
            -- A newer positive modification must never mask an older real return.
            INSERT #Repair VALUES (131302, 42, 1, 4, 1, '1405/01/01', 200);
            """, new { town, radif, cause, type, serial, date });
        string sql = GetQuery().Replace("[131302].dbo.Repair", "#Repair", StringComparison.Ordinal);
        RepairedOutputDto? result = await db.QueryFirstOrDefaultAsync<RepairedOutputDto>(sql, new RepairDateValidateDto
        {
            ZoneId = 131302,
            CustomerNumber = 42,
            ReturnCauseId = 1,
            FromDateJalali = "1401/01/01",
            ToDateJalali = "1405/01/01"
        });
        if (expected)
        {
            Assert.NotNull(result);
            Assert.Equal(date, result.RegisterDateJalali);
            Assert.Equal(100L, result.Amount);
        }
        else
            Assert.Null(result);
    }

    private static string GetQuery()
    {
        Type type = typeof(IRepairQueryService).Assembly.GetTypes().Single(candidate =>
            candidate.Name == "RepairQueryService" && typeof(IRepairQueryService).IsAssignableFrom(candidate));
        object service = Activator.CreateInstance(type, new ConfigurationBuilder().Build())!;
        return (string)type.GetMethod("GetDateValidateQuery", BindingFlags.Instance | BindingFlags.NonPublic)!
            .Invoke(service, ["131302"])!;
    }
}
