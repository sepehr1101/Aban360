using System.Reflection;
using System.Text.RegularExpressions;
using Aban360.ReportPool.Application.Extensions;
using Aban360.ReportPool.Application.Features.BuiltsIns.PaymentTransacionts.Handlers.Contracts;
using Aban360.ReportPool.Persistence.Extentions;
using Aban360.ReportPool.Persistence.Features.BuiltIns.PaymentTransactions.Contracts;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

public sealed class ConnectDisconnectReportTests
{
    [Fact]
    public void ReportHandlersResolveWithReportPoolRegistrations()
    {
        using ServiceProvider provider = CreateProvider();
        using IServiceScope scope = provider.CreateScope();
        IServiceProvider services = scope.ServiceProvider;

        IConnectDisconnectReportQueryService queryService = services.GetRequiredService<IConnectDisconnectReportQueryService>();
        Assert.Equal(typeof(IConnectDisconnectReportQueryService).Assembly, queryService.GetType().Assembly);
        Assert.NotNull(services.GetRequiredService<IConnectDisconnectMainHandler>());
        Assert.NotNull(services.GetRequiredService<IConnectDisconnectMainWithCompanyHandler>());
        Assert.NotNull(services.GetRequiredService<IConnectDisconnectDetailHandler>());
        Assert.NotNull(services.GetRequiredService<IConnectDisconnectDetailWithCompanyHandler>());
        Assert.NotNull(services.GetRequiredService<IConnectDisconnectVeryDetailHandler>());
        Assert.DoesNotContain(typeof(IConnectDisconnectMainHandler).Assembly.GetReferencedAssemblies(),
            reference => reference.Name == "Aban360.ClaimPool.Persistence");
    }

    [Theory]
    [InlineData(true, "CommandDateTime")]
    [InlineData(false, "ResultDateTime")]
    public void AllReportQueriesKeepTheirDateFiltersAndGrouping(bool isRegisterDate, string dateColumn)
    {
        using ServiceProvider provider = CreateProvider();
        using IServiceScope scope = provider.CreateScope();
        IConnectDisconnectReportQueryService service = scope.ServiceProvider.GetRequiredService<IConnectDisconnectReportQueryService>();

        string main = GetSql(service, "GetMainReportQuery", false, isRegisterDate);
        string mainByCompany = GetSql(service, "GetMainReportQuery", true, isRegisterDate);
        string detail = GetSql(service, "GetDetailReportQuery", false, isRegisterDate);
        string detailByCompany = GetSql(service, "GetDetailReportQuery", true, isRegisterDate);
        string veryDetail = GetSql(service, "GetByDateConditionQuery", isRegisterDate);

        foreach (string sql in new[] { main, mainByCompany, detail, detailByCompany, veryDetail })
        {
            Assert.Contains("From CustomerWarehouse.dbo.ConnectDisconnect", sql);
            Assert.Contains($"FORMAT(CAST( {dateColumn} AS DATE),'yyyy/MM/dd','fa') BETWEEN @FromDateJalali AND @ToDateJalali", sql);
        }

        Assert.Contains("ZoneId IN @ZoneIds", main);
        Assert.Contains("ZoneId IN @ZoneIds", mainByCompany);
        Assert.Contains("ZoneId = @ZoneId", detail);
        Assert.Contains("ZoneId = @ZoneId", detailByCompany);
        Assert.Contains("ZoneId=@ZoneId", veryDetail);
        Assert.Contains("GROUP BY ZoneTitle, TypeTitle ORDER BY", main);
        Assert.Contains("GROUP BY ZoneTitle, CompanyTitle, TypeTitle ORDER BY", mainByCompany);
        Assert.Contains("GROUP BY ZoneTitle, TypeTitle, CommandCauseTitle, ResultTitle ORDER BY", detail);
        Assert.Contains("GROUP BY ZoneTitle, CompanyTitle, TypeTitle, CommandCauseTitle, ResultTitle ORDER BY", detailByCompany);
        Assert.Contains("TRIM(BillId) BillId", veryDetail);
        Assert.DoesNotContain("GROUP BY", veryDetail);
    }

    private static ServiceProvider CreateProvider()
    {
        ServiceCollection services = new();
        services.AddSingleton<IConfiguration>(new ConfigurationBuilder().Build());
        services.AddReportPoolApplicationInjections();
        services.AddReportPoolPersistenceInjections();
        return services.BuildServiceProvider(validateScopes: true);
    }

    private static string GetSql(IConnectDisconnectReportQueryService service, string methodName, params object[] arguments)
    {
        MethodInfo method = service.GetType().GetMethod(methodName, BindingFlags.Instance | BindingFlags.NonPublic)!;
        return Regex.Replace((string)method.Invoke(service, arguments)!, @"\s+", " ").Trim();
    }
}
