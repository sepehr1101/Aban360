using System.Data;
using System.Reflection;
using System.Text.Json;
using System.Text.RegularExpressions;
using Aban360.Common.BaseEntities;
using Aban360.ReportPool.Application.Extensions;
using Aban360.ReportPool.Application.Features.WaterInvoice.Handler.Contracts;
using Aban360.ReportPool.Domain.Constants;
using Aban360.ReportPool.Domain.Features.BuiltIns.ServiceLinkTransaction.Outputs;
using Aban360.ReportPool.Domain.Features.BuiltIns.WaterTransactions.Inputs;
using Aban360.ReportPool.Domain.Features.InvoiceInfo.Dto;
using Aban360.ReportPool.Persistence.Features.BuiltIns.ServiceLinkTransactions.Contracts;
using Aban360.ReportPool.Persistence.Features.BuiltIns.WaterTransactions.Contracts;
using Dapper;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Xunit;
using IBillQueryService = Aban360.ReportPool.Persistence.Features.WaterInvoice.Contracts.IBillQueryService;

public sealed class RecentReportColumnsTests
{
    [Theory]
    [InlineData(true, "WaterRegisterDateJalali", "WaterRequestDate")]
    [InlineData(false, "SewageRegisterDateJalali", "SewageRequestDate")]
    public void UsageGroupsSumClientCapacityForInstallationAndRequest(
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
        Assert.Contains("SUM(CONVERT(bigint, ISNULL(c.ContractCapacity, 0))) AS ContractualCapacity", request);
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
    public async Task BillItemDetailsExposeAll18DiscountAmountsAlongsideCharges()
    {
        string query = GetQuery(typeof(IBillQueryService).Assembly,
            "Aban360.ReportPool.Persistence.Features.WaterInvoice.Implementations.BillQueryService",
            "GetItemsByBillIdQuery");
        Assert.Contains("From CustomerWarehouse.dbo.Bills", query);
        Assert.EndsWith("Where Id=@id", query);

        string[] chargeNames =
        [
            "AbBaha", "FazelabBaha", "AbonmanAb", "AbonmanFazelab", "Maliat", "Tabsare2",
            "Tabsare2_3", "Jarime", "Abresani", "JavaniJamiat", "FaslGarm", "ZaribTadil",
            "Tabsare3Ab", "Tabsare3Fazelab", "TabsareAbonmanFazelab", "GhanonBoodje",
            "JavazemKahande", "AvarezSanati"
        ];
        const int billRowId = 42;
        using DataTable result = new();
        result.Columns.Add("Id", typeof(int));
        DataRow row = result.NewRow();
        row["Id"] = billRowId;
        List<(string Name, long Value)> expected = [];

        for (int index = 0; index < chargeNames.Length; index++)
        {
            int item = index + 1;
            string chargeName = chargeNames[index];
            string discountName = chargeName + "Discount";
            Assert.Contains($"Item{item} {chargeName},", query);
            Assert.Matches($@"ISNULL\(ItemOff{item}, 0\) {discountName}(?:,| From)", query);

            AddResultColumn(chargeName, item * 100L);
            AddResultColumn(discountName, (int.MaxValue + (long)item) * (item % 2 == 0 ? 1 : -1));
        }

        result.Rows.Add(row);
        using DataTableReader reader = result.CreateDataReader();
        Assert.True(reader.Read());
        BillItemsGetDto bill = reader.GetRowParser<BillItemsGetDto>()(reader);

        ServiceCollection services = new();
        services.AddReportPoolApplicationInjections();
        services.AddSingleton(Proxy.For<IBillQueryService>((method, args) =>
        {
            Assert.Equal(nameof(IBillQueryService.Get), method.Name);
            Assert.Equal(billRowId, Assert.Single(args));
            return Task.FromResult(bill);
        }));
        using ServiceProvider provider = services.BuildServiceProvider();
        IBillItemsDetailGetByBillIdHandler handler = provider.GetRequiredService<IBillItemsDetailGetByBillIdHandler>();
        FlatReportOutput<BillItemsHeaderOutputDto, BillItemsDataOutputDto> report =
            await handler.Handle(billRowId, CancellationToken.None);

        Assert.Equal(billRowId, report.ReportHeader.Id);
        AssertJsonNumbers(report.ReportData, expected.ToArray());

        void AddResultColumn(string name, long value)
        {
            result.Columns.Add(name, typeof(long));
            row[name] = value;
            expected.Add((JsonNamingPolicy.CamelCase.ConvertName(name), value));
        }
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
        Type serviceType = assembly.GetType(serviceName) ?? assembly.GetTypes().Single(type => type.Name == serviceName);
        object service = Activator.CreateInstance(serviceType, new ConfigurationBuilder().Build())!;
        MethodInfo method = serviceType.GetMethod(methodName, BindingFlags.Instance | BindingFlags.NonPublic)!;
        string query = (string)method.Invoke(service, arguments)!;
        return Regex.Replace(query, @"\s+", " ").Trim();
    }
}
