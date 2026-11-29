using System.Reflection;
using System.Text.Json;
using System.Text.RegularExpressions;
using Aban360.ReportPool.Domain.Constants;
using Aban360.ReportPool.Domain.Features.BuiltIns.ServiceLinkTransaction.Outputs;
using Aban360.ReportPool.Domain.Features.BuiltIns.WaterTransactions.Inputs;
using Aban360.ReportPool.Persistence.Features.BuiltIns.ServiceLinkTransactions.Contracts;
using Aban360.ReportPool.Persistence.Features.BuiltIns.WaterTransactions.Contracts;
using Microsoft.Extensions.Configuration;
using Xunit;

public sealed class RecentReportColumnsTests
{
    [Theory]
    [InlineData(true, "WaterRegisterDateJalali", "WaterRequestDate")]
    [InlineData(false, "SewageRegisterDateJalali", "SewageRequestDate")]
    public void InstallationGroupsSumClientCapacityOnlyForInstallation(
        bool isWater, string installationDate, string requestDate)
    {
        Assembly assembly = typeof(ISewageWaterInstallationSummaryByUsageGroupQueryService).Assembly;
        const string serviceName = "SewageWaterInstallationSummaryByUsageGroupQueryService";
        string installation = GetQuery(assembly, serviceName, "GetGroupedByUsageGroupQuery",
            isWater, InstallOrRequestOrInstallDepartmentEnum.Install);
        string request = GetQuery(assembly, serviceName, "GetGroupedByUsageGroupQuery",
            isWater, InstallOrRequestOrInstallDepartmentEnum.Request);

        Assert.Contains("FROM [CustomerWarehouse].dbo.Clients c", installation, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("SUM(CONVERT(bigint, ISNULL(c.ContractCapacity, 0))) AS ContractualCapacity", installation);
        Assert.Contains("c.RN=1", installation);
        Assert.Contains($"c.{installationDate} BETWEEN @FromDateJalali AND @ToDateJalali", installation);
        Assert.Contains("GROUP BY u2.Title", installation);
        Assert.Contains($"c.{requestDate} BETWEEN @FromDateJalali AND @ToDateJalali", request);
        Assert.DoesNotContain("ContractualCapacity", request);
    }

    [Fact]
    public void MeterLifeSummaryAggregatesSnapshotColumnsWithinExistingGroups()
    {
        string query = GetQuery(typeof(IMeterLifeService).Assembly, "MeterLifeService", "GetSummaryQuery");

        Assert.Contains("From CustomerWarehouse.dbo.MeterLife m", query);
        foreach (string column in new[] { "DomesticCount", "CommercialCount", "OtherCount", "ContractualCapacity" })
            Assert.Contains($"SUM(CONVERT(bigint, ISNULL(m.{column}, 0))) AS {column}", query);

        Assert.Contains(
            "SUM(CONVERT(bigint, ISNULL(m.DomesticCount, 0))) + " +
            "SUM(CONVERT(bigint, ISNULL(m.CommercialCount, 0))) + " +
            "SUM(CONVERT(bigint, ISNULL(m.OtherCount, 0))) AS TotalUnit", query);
        Assert.Contains("ZoneId IN @zoneIds AND UsageId IN @usageIds", query);
        Assert.Contains("GROUP By m.ZoneTitle", query);
    }

    [Fact]
    public void ConsumptionManagementProjectsClientUnitsAndExcludesCollectedSubscriptions()
    {
        string query = GetQuery(typeof(IConsumptionManagementQueryService).Assembly,
            "ConsumptionManagementQueryService", "GetQuery");

        foreach (string column in new[] { "DomesticCount", "CommercialCount", "OtherCount" })
            Assert.Contains($"ISNULL(c.{column}, 0) {column}", query);

        Assert.Contains("CONVERT(bigint, ISNULL(c.DomesticCount, 0)) + " +
                        "ISNULL(c.CommercialCount, 0) + ISNULL(c.OtherCount, 0) TotalUnit", query);
        Assert.Contains("Left Join CustomerWarehouse.dbo.Clients c ON b1.ZoneId=c.ZoneId AND b1.CustomerNumber=c.CustomerNumber", query);
        Assert.EndsWith("WHERE c.ToDayJalali IS NULL AND (c.DeletionStateId IS NULL OR c.DeletionStateId <> 5)",
            query, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void ReportRowsExposeNewColumnsAsJsonNumbersWithoutTruncatingTotals()
    {
        const long largeTotal = (long)int.MaxValue + 6;
        AssertJsonNumbers(new SewageWaterInstallationSummaryByUsageGroupDataOutputDto
        {
            ContractualCapacity = largeTotal
        }, ("contractualCapacity", largeTotal));
        AssertJsonNumbers(new MeterLifeSummaryDataOutputDto
        {
            DomesticCount = int.MaxValue, CommercialCount = 2, OtherCount = 4,
            TotalUnit = largeTotal, ContractualCapacity = largeTotal
        }, ("domesticCount", int.MaxValue), ("commercialCount", 2), ("otherCount", 4),
            ("totalUnit", largeTotal), ("contractualCapacity", largeTotal));
        AssertJsonNumbers(new ConsumptionManagementDataOutputDto
        {
            DomesticCount = int.MaxValue, CommercialCount = 2, OtherCount = 4, TotalUnit = largeTotal
        }, ("domesticCount", int.MaxValue), ("commercialCount", 2), ("otherCount", 4), ("totalUnit", largeTotal));
    }

    private static void AssertJsonNumbers<T>(T row, params (string Name, long Value)[] columns)
    {
        JsonElement json = JsonSerializer.SerializeToElement(row, new JsonSerializerOptions(JsonSerializerDefaults.Web));
        foreach ((string name, long value) in columns)
            Assert.Equal(value, json.GetProperty(name).GetInt64());
    }

    private static string GetQuery(Assembly assembly, string serviceName, string methodName, params object[] arguments)
    {
        Type serviceType = assembly.GetTypes().Single(type => type.Name == serviceName);
        object service = Activator.CreateInstance(serviceType, new ConfigurationBuilder().Build())!;
        MethodInfo method = serviceType.GetMethod(methodName, BindingFlags.Instance | BindingFlags.NonPublic)!;
        string query = (string)method.Invoke(service, arguments)!;
        return Regex.Replace(query, @"\s+", " ").Trim();
    }
}
