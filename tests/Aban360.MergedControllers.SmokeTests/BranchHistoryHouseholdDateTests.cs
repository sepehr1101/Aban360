using System.Reflection;
using System.Text.RegularExpressions;
using Aban360.ReportPool.Domain.Features.ConsumersInfo.Dto;
using Aban360.ReportPool.Persistence.Features.ConsumersInfo.Contracts;
using Dapper;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.Configuration;
using Xunit;

public sealed class BranchHistoryHouseholdDateTests
{
    [Fact]
    public void HouseholdDateIsProjectedFromCurrentClientWithoutSeparateHistoryQuery()
    {
        string sql = Regex.Replace(GetQuery(), @"\s+", " ");
        Assert.Contains("c.HouseholdDateJalali AS HouseholdCountStartDate", sql);
        Assert.Contains("c.BillId=@billId AND c.ToDayJalali is null", sql);
        Assert.DoesNotContain("FamilyCount", sql);
        Assert.Null(GetServiceType().GetMethod("GetLatestHouseholdDateQuery", BindingFlags.Instance | BindingFlags.NonPublic));
    }

    [OldCalcSqlTheory]
    [InlineData("1404/03/01", 2)]
    [InlineData("1404/03/01", 0)]
    [InlineData(null, 0)]
    [InlineData("", 0)]
    [InlineData("0001/01/01", 0)]
    public async Task CurrentDateIsReturnedEvenWhenHistoricalDateIsNewer(string? currentDate, int familyCount)
    {
        await using SqlConnection db = new(Environment.GetEnvironmentVariable(OldCalcSqlTheoryAttribute.ConnectionVariable)!);
        await db.OpenAsync();
        await db.ExecuteAsync("""
            CREATE TABLE #Clients (
                BillId varchar(20), ZoneId int, CustomerNumber int, DeletionStateTitle nvarchar(50),
                BranchType nvarchar(50), WaterRequestDate varchar(10), PhysicalWaterInstallDateJalali varchar(10),
                WaterRegisterDateJalali varchar(10), RegisterDayJalali varchar(10), HouseholdDateJalali varchar(10) NULL,
                FamilyCount int, ToDayJalali varchar(10) NULL, SewageRequestDate varchar(10),
                PhysicalSewageInstallDateJalali varchar(10), SewageRegisterDateJalali varchar(10));
            INSERT #Clients (BillId, ZoneId, CustomerNumber, RegisterDayJalali, HouseholdDateJalali, FamilyCount, ToDayJalali)
            VALUES ('123456789', 131302, 42, '1405/01/01', '1405/01/01', 3, '1405/02/01'),
                   ('123456789', 131302, 42, '1405/02/01', @currentDate, @familyCount, NULL),
                   ('987654321', 131302, 43, '1405/03/01', '1405/03/01', 2, NULL);
            """, new { currentDate, familyCount });

        string sql = GetQuery().Replace("[CustomerWarehouse].dbo.Clients", "#Clients", StringComparison.Ordinal);
        BranchHistoryInfoDto result = await db.QuerySingleAsync<BranchHistoryInfoDto>(sql, new { billId = "123456789" });
        Assert.Equal(currentDate, result.HouseholdCountStartDate);
        Assert.Equal("1405/02/01", result.LattestChangeMianInfoDate);
        Assert.Equal("42", result.CustomerNumber);
    }

    private static Type GetServiceType() => typeof(IBranchHistoryInfoService).Assembly.GetTypes().Single(type =>
        type.Name == "BranchHistoryInfoService" && typeof(IBranchHistoryInfoService).IsAssignableFrom(type));

    private static string GetQuery()
    {
        Type type = GetServiceType();
        object service = Activator.CreateInstance(type, new ConfigurationBuilder().Build())!;
        return (string)type.GetMethod("GetBranchHistorySummaryDtoWithClientDbQuery", BindingFlags.Instance | BindingFlags.NonPublic)!
            .Invoke(service, null)!;
    }
}
