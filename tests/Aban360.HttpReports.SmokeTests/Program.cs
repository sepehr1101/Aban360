using Aban360.Common.Caching;
using Aban360.Common.Exceptions;
using Aban360.ReportPool.Application.Extensions;
using Aban360.SystemPool.Domain.Features.Logging.Dto.Input;
using Aban360.SystemPool.Domain.Features.Logging.Dto.Output;
using Aban360.SystemPool.Persistence.Features.Logging.Queries.Contracts;
using Aban360.SystemPool.Application.Features.Logging.Services;
using Microsoft.Extensions.DependencyInjection;

public sealed class ExistingScenariosTests
{
    [Xunit.Fact]
    public Task ExistingScenarios() => Main([]);

    internal static async Task Main(string[] args)
    {

        var query = new CaptureQuery();
        ServiceCollection services = new();
        services.AddReportPoolApplicationInjections();
        using ServiceProvider provider = services.BuildServiceProvider();
        ReportQueryCache cache = provider.GetRequiredService<ReportQueryCache>();
        var handler = (IHttpLogQueriesService)Activator.CreateInstance(typeof(IHttpLogQueriesService).Assembly.GetType("Aban360.SystemPool.Application.Features.Logging.Services.HttpLogQueriesService", true)!, new object?[] { null, query, cache })!;
        HttpRequestReportInput Valid() => new() { FromDate = "1405/01/01", ToDate = "1405/01/02" };
        void Assert(bool value) { if (!value) throw new Exception("Assertion failed"); }
        await handler.HttpRequestReportAsync(Valid(), HttpRequestReportKind.Summary, default);
        Assert(query.From == new DateTime(2026, 3, 21) && query.To == new DateTime(2026, 3, 22));
        var persian = Valid(); persian.FromDate = "۱۴۰۵/۰۱/۰۱";
        await handler.HttpRequestReportAsync(persian, HttpRequestReportKind.Users, default);
        Assert(query.From == new DateTime(2026, 3, 21));
        foreach (var bad in new[] {
            new HttpRequestReportInput { FromDate = "1405/+1/01", ToDate = "1405/01/02" },
            new HttpRequestReportInput { FromDate = "1405/½1/01", ToDate = "1405/01/02" },
            new HttpRequestReportInput { FromDate = "1405/12/30", ToDate = "1406/01/02" },
            new HttpRequestReportInput { FromDate = "1405/01/02", ToDate = "1405/01/01" },
            new HttpRequestReportInput { FromDate = "1405/01/01", ToDate = "1405/03/01" },
            new HttpRequestReportInput { FromDate = "1405/01/01", ToDate = "1405/01/02", FromTime = "25:00" },
            new HttpRequestReportInput { FromDate = "1405/01/01", ToDate = "1405/01/02", PageSize = 201 } })
        {
            var count = query.Calls;
            try { await handler.HttpRequestReportAsync(bad, HttpRequestReportKind.Summary, default); throw new Exception("Invalid input accepted"); }
            catch (InvalidDateException) { Assert(query.Calls == count); }
        }
        var filtered = Valid(); filtered.UserId = "42"; filtered.RouteTemplate = "/users/{id}"; filtered.Page = 2;
        using var source = new CancellationTokenSource();
        await handler.HttpRequestReportAsync(filtered, HttpRequestReportKind.Requests, source.Token);
        Assert(query.Input == filtered && query.Kind == HttpRequestReportKind.Requests && query.Token == source.Token);
        int requestCalls = query.Calls;
        await handler.HttpRequestReportAsync(filtered, HttpRequestReportKind.Requests, source.Token);
        Assert(query.Calls == requestCalls + 1);
        await handler.HttpRequestReportAsync(filtered, HttpRequestReportKind.Summary, default);
        Assert(query.Input!.Page == 1 && query.Input.UserId == "42" && filtered.Page == 2);
        int summaryCalls = query.Calls;
        filtered.PageSize = 2;
        await handler.HttpRequestReportAsync(filtered, HttpRequestReportKind.Summary, default);
        Assert(query.Calls == summaryCalls);

        foreach (HttpRequestReportKind kind in new[] { HttpRequestReportKind.TopUsers, HttpRequestReportKind.SlowRoutes, HttpRequestReportKind.ErrorRates })
        {
            HttpRequestReportInput dashboard = Valid();
            dashboard.PageSize = 20;
            int queryCalls = query.Calls;
            HttpRequestReportOutput first = (await handler.HttpRequestReportAsync(dashboard, kind, source.Token)).Single();
            Assert(query.Calls == queryCalls + 1 && query.Kind == kind && query.Input!.PageSize == 20 && query.Token == source.Token);
            first.RequestCount = 99;
            dashboard.FromDate = "۱۴۰۵/۰۱/۰۱";
            HttpRequestReportOutput second = (await handler.HttpRequestReportAsync(dashboard, kind, source.Token)).Single();
            Assert(query.Calls == queryCalls + 1 && second.RequestCount == 1);

            dashboard.Page = 2;
            await handler.HttpRequestReportAsync(dashboard, kind, source.Token);
            Assert(query.Calls == queryCalls + 2 && query.Input!.Page == 2);
            dashboard.RouteTemplate = "/filtered";
            await handler.HttpRequestReportAsync(dashboard, kind, source.Token);
            Assert(query.Calls == queryCalls + 3 && query.Input!.RouteTemplate == "/filtered");
            dashboard.UserId = Guid.Empty.ToString();
            await handler.HttpRequestReportAsync(dashboard, kind, source.Token);
            Assert(query.Calls == queryCalls + 4 && query.Input!.UserId == dashboard.UserId);
            dashboard.ToTime = "01:00";
            await handler.HttpRequestReportAsync(dashboard, kind, source.Token);
            Assert(query.Calls == queryCalls + 5 && query.To.Hour == 1);
        }
        Console.WriteLine("All HTTP report handler checks passed (dates, validation, filters, paging, cancellation).");
    }
}

sealed class CaptureQuery : IHttpRequestReportQueryService
{
    public DateTime From, To;
    public int Calls;
    public HttpRequestReportInput? Input;
    public HttpRequestReportKind Kind;
    public CancellationToken Token;
    public Task<IEnumerable<HttpRequestReportOutput>> Get(DateTime from, DateTime to, HttpRequestReportInput input, HttpRequestReportKind kind, CancellationToken cancellationToken)
    {
        From = from; To = to; Input = input; Kind = kind; Token = cancellationToken; Calls++;
        return Task.FromResult<IEnumerable<HttpRequestReportOutput>>([new() { RequestCount = 1 }]);
    }
}
