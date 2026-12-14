using System.Reflection;
using System.Text.Json;
using System.Text.RegularExpressions;
using Aban360.Common.BaseEntities;
using Aban360.Common.Extensions;
using Aban360.ReportPool.Application.Extensions;
using Aban360.ReportPool.Application.Features.BuiltsIns.ServiceLinkTransactions.Handlers.Contracts;
using Aban360.ReportPool.Domain.Constants;
using Aban360.ReportPool.Domain.Features.BuiltIns.ServiceLinkTransaction.Inputs;
using Aban360.ReportPool.Domain.Features.BuiltIns.ServiceLinkTransaction.Outputs;
using Aban360.ReportPool.Persistence.Features.BuiltIns.ServiceLinkTransactions.Contracts;
using FluentValidation;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

public sealed class ConnectionCapacityTests
{
    private const string CapacitySum = "SUM(CONVERT(bigint, ISNULL(c.ContractCapacity, 0))) AS ContractualCapacity";
    private const long Large = (long)int.MaxValue + 20;

    [Theory]
    [InlineData(true, "WaterRequestDate", "WaterRegisterDateJalali", "PhysicalWaterInstallDateJalali")]
    [InlineData(false, "SewageRequestDate", "SewageRegisterDateJalali", "PhysicalSewageInstallDateJalali")]
    public void AllSharedQueryShapesReturnCapacityWithoutChangingDateFilters(
        bool isWater, string request, string install, string physical)
    {
        foreach ((InstallOrRequestOrInstallDepartmentEnum mode, string date) in new[]
        {
            (InstallOrRequestOrInstallDepartmentEnum.Request, request),
            (InstallOrRequestOrInstallDepartmentEnum.Install, install),
            (InstallOrRequestOrInstallDepartmentEnum.InstallDepartment, physical)
        })
        {
            const string service = "SewageWaterInstallationDetailQueryService";
            string detail = Query(service, "GetDetailsQuery", isWater, mode);
            Assert.Contains("ISNULL(c.ContractCapacity, 0) AS ContractualCapacity", detail);
            Assert.Contains($"c.{date} BETWEEN @FromDateJalali AND @ToDateJalali", detail);
            foreach (string summary in new[]
            {
                Query(service, "GetGroupedQuery", isWater, mode, "UsageTitle"),
                Query(service, "GetGroupedQuery", isWater, mode, false, "ZoneTitle", null),
                Query(service, "GetGroupedQuery", isWater, mode, true, "ZoneTitle", "UsageTitle"),
                Query(service, "GetGroupedByUsageGroupQuery", isWater, mode)
            })
            {
                Assert.Contains(CapacitySum, summary);
                Assert.Single(Regex.Matches(summary, @"AS ContractualCapacity\b").Cast<Match>());
                Assert.Contains("FROM [CustomerWarehouse].dbo.Clients c", summary, StringComparison.OrdinalIgnoreCase);
                Assert.Contains("c.RN=1", summary);
                Assert.Contains($"c.{date} BETWEEN @FromDateJalali AND @ToDateJalali", summary);
            }
        }

        const string nonInstalled = "SewageWaterRequestNonInstalledDetailQueryService";
        string nonInstalledDetail = Query(nonInstalled, "GetDetailsQuery", isWater);
        Assert.Contains("ISNULL(c.ContractCapacity, 0) AS ContractualCapacity", nonInstalledDetail);
        foreach (string grouping in new[] { "ZoneTitle", "UsageTitle" })
        {
            string summary = Query(nonInstalled, "GetGroupedQuery", isWater, grouping);
            Assert.Contains(CapacitySum, summary);
            Assert.Contains($"c.{request} BETWEEN @FromDateJalali AND @ToDateJalali", summary);
            Assert.Contains($"c.{install}<'1330/01/01' OR c.{install}>@ToDateJalali", summary);
        }

        const string codeService = "SewageWaterRequestSummaryByZoneWithStringCodeQueryService";
        string zone = Query(codeService, "GetQuery", isWater, true);
        string village = Query(codeService, "GetQuery", isWater, false);
        Assert.Contains(CapacitySum, zone);
        Assert.Contains(CapacitySum, village);
        Assert.DoesNotContain("JOIN [Db70].dbo.Village", zone);
        Assert.Contains("t51.C0=v.ZoneId AND c.VillageId=v.VillageId", village);
    }

    [Fact]
    public async Task AllGroupedHandlersPreserveCapacityInNestedAndFlatRows()
    {
        ServiceCollection services = new();
        services.AddReportPoolApplicationInjections();
        services.AddSingleton<IValidator<SewageWaterRequestInputDto>>(new InlineValidator<SewageWaterRequestInputDto>());
        services.AddSingleton<IValidator<SewageWaterInstallationInputDto>>(new InlineValidator<SewageWaterInstallationInputDto>());
        services.AddSingleton<IValidator<SewageWaterRequestNonInstalledInputDto>>(new InlineValidator<SewageWaterRequestNonInstalledInputDto>());

        SewageWaterRequestSummaryDataOutputDto[] requests =
        [
            new() { RegionTitle = "R", ItemTitle = "A", ContractualCapacity = Large },
            new() { RegionTitle = "R", ItemTitle = "B", ContractualCapacity = 7 }
        ];
        SewageWaterInstallationSummaryDataOutputDto[] installations =
        [
            new() { RegionTitle = "R", ItemTitle = "A", ZoneTitle = "A", ContractualCapacity = Large },
            new() { RegionTitle = "R", ItemTitle = "B", ZoneTitle = "B", ContractualCapacity = 7 }
        ];
        SewageWaterRequestNonInstalledSummaryDataOutputDto[] nonInstalled =
        [
            new() { RegionTitle = "R", ZoneTitle = "A", ContractualCapacity = Large },
            new() { RegionTitle = "R", ZoneTitle = "B", ContractualCapacity = 7 }
        ];
        ReportOutput<SewageWaterRequestSummaryHeaderOutputDto, SewageWaterRequestSummaryDataOutputDto> requestResult =
            new("Request", new() { SumContractualCapacity = Large + 7 }, requests);
        ReportOutput<SewageWaterInstallationSummaryHeaderOutputDto, SewageWaterInstallationSummaryDataOutputDto> installResult =
            new("Install", new() { ContractualCapacity = Large + 7 }, installations);
        ReportOutput<SewageWaterRequestNonInstalledHeaderOutputDto, SewageWaterRequestNonInstalledSummaryDataOutputDto> nonInstalledResult =
            new("NonInstalled", new() { SumContractualCapacity = Large + 7 }, nonInstalled);

        services.AddSingleton(Proxy.For<ISewageWaterRequestSummaryByZoneQueryService>((_, _) => Task.FromResult(requestResult)));
        services.AddSingleton(Proxy.For<ISewageWaterInstallationSummaryByZoneIdQueryService>((_, _) => Task.FromResult(installResult)));
        services.AddSingleton(Proxy.For<ISewageWaterInstallationDepartmentSummaryByZoneIdQueryService>((_, _) => Task.FromResult(installResult)));
        services.AddSingleton(Proxy.For<ISewageWaterRequestNonInstalledSummaryByZoneQueryService>((_, _) => Task.FromResult(nonInstalledResult)));
        using ServiceProvider provider = services.BuildServiceProvider();
        using IServiceScope scope = provider.CreateScope();
        IServiceProvider sp = scope.ServiceProvider;

        ISewageWaterRequestSummaryByZoneGroupingHandler req = sp.GetRequiredService<ISewageWaterRequestSummaryByZoneGroupingHandler>();
        AssertGrouped(await req.Handle(new(), CancellationToken.None), x => x.ContractualCapacity);
        AssertFlat(await req.HandleFlat(new(), CancellationToken.None), x => x.ContractualCapacity, x => x.IsFirstRow);
        ISewageWaterInstallationSummaryByZoneIdGroupingHandler inst = sp.GetRequiredService<ISewageWaterInstallationSummaryByZoneIdGroupingHandler>();
        AssertGrouped(await inst.Handle(new(), CancellationToken.None), x => x.ContractualCapacity);
        AssertFlat(await inst.HandleFlat(new(), CancellationToken.None), x => x.ContractualCapacity, x => x.IsFirstRow);
        ISewageWaterInstallationDepartmentSummaryByZoneIdGroupingHandler dept = sp.GetRequiredService<ISewageWaterInstallationDepartmentSummaryByZoneIdGroupingHandler>();
        AssertGrouped(await dept.Handle(new(), CancellationToken.None), x => x.ContractualCapacity);
        AssertFlat(await dept.HandleFlat(new(), CancellationToken.None), x => x.ContractualCapacity, x => x.IsFirstRow);
        ISewageWaterRequestNonInstalledSummaryByZoneGroupedHandler pending = sp.GetRequiredService<ISewageWaterRequestNonInstalledSummaryByZoneGroupedHandler>();
        AssertGrouped(await pending.Handle(new(), CancellationToken.None), x => x.ContractualCapacity);
        AssertFlat(await pending.HandleFlat(new(), CancellationToken.None), x => x.ContractualCapacity, x => x.IsFirstRow);
    }

    [Fact]
    public void RequestSummaryPreservesLegacyJsonNameAndExportsSingleCapacityColumn()
    {
        SewageWaterRequestSummaryDataOutputDto row = new() { ContractualCapacity = Large };
        JsonElement json = JsonSerializer.SerializeToElement(row, new JsonSerializerOptions(JsonSerializerDefaults.Web));
        Assert.Equal(Large, json.GetProperty("contractualCapacity").GetInt64());
        Assert.Equal(Large, json.GetProperty("contractualCapcity").GetInt64());

        MethodInfo translate = typeof(ExcelManagement).GetMethod("TranslateData", BindingFlags.Static | BindingFlags.NonPublic)!
            .MakeGenericMethod(typeof(SewageWaterRequestSummaryDataOutputDto));
        List<Dictionary<string, object>> translated = (List<Dictionary<string, object>>)translate.Invoke(null,
            new object?[] { new[] { row }, null })!;
        Dictionary<string, object> columns = Assert.Single(translated);
        Assert.Equal(Large, columns["\u0638\u0631\u0641\u06cc\u062a \u0642\u0631\u0627\u0631\u062f\u0627\u062f\u06cc"]);
        Assert.DoesNotContain("ContractualCapcity", columns.Keys);
        Assert.DoesNotContain("ContractualCapacity", columns.Keys);
    }

    private static void AssertGrouped<THeader, TRow>(ReportOutput<THeader, ReportOutput<TRow, TRow>> result, Func<TRow, long> capacity)
    {
        ReportOutput<TRow, TRow> group = Assert.Single(result.ReportData);
        Assert.Equal(Large + 7, capacity(group.ReportHeader));
        Assert.Equal(new[] { Large, 7L }, group.ReportData.Select(capacity));
    }

    private static void AssertFlat<THeader, TRow>(ReportOutput<THeader, TRow> result, Func<TRow, long> capacity, Func<TRow, bool> isFirst)
    {
        Assert.Equal(new[] { Large + 7, Large, 7L }, result.ReportData.Select(capacity));
        Assert.Equal(new[] { true, false, false }, result.ReportData.Select(isFirst));
    }

    private static string Query(string serviceName, string methodName, params object?[] arguments)
    {
        Assembly assembly = typeof(ISewageWaterInstallationDetailQueryService).Assembly;
        Type type = assembly.GetTypes().Single(t => t.Name == serviceName);
        object service = Activator.CreateInstance(type, new ConfigurationBuilder().Build())!;
        MethodInfo method = type.GetMethods(BindingFlags.Instance | BindingFlags.NonPublic)
            .Single(m => m.Name == methodName && m.GetParameters().Length == arguments.Length);
        return Regex.Replace((string)method.Invoke(service, arguments)!, @"\s+", " ").Trim();
    }
}
