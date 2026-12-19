using System.Reflection;
using Aban360.Api.Controllers.V1;
using Aban360.Api.Controllers.V1.SystemPool.Logging.Queries;
using Aban360.Api.Middleware;
using Aban360.SystemPool.Application.Features.Logging.Services;
using Aban360.SystemPool.Domain.Features.Logging.Dto.Input;
using Aban360.SystemPool.Domain.Features.Logging.Dto.Output;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ApiExplorer;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using System.Security.Claims;
using Serilog;
using Serilog.Core;
using Serilog.Events;
using Serilog.Extensions.Logging;
using Swashbuckle.AspNetCore.Swagger;

public sealed class ExistingScenariosTests
{
    [Xunit.Fact]
    public Task ExistingScenarios() => Main([]);

    internal static async Task Main(string[] args)
    {

        var builder = WebApplication.CreateBuilder(args);
        builder.Services.AddControllers().AddApplicationPart(typeof(BaseController).Assembly);
        builder.Services.AddEndpointsApiExplorer();
        typeof(BaseController).Assembly.GetType("Aban360.Api.Extensions.ConfigureSwagger", true)!
            .GetMethod("AddSwaggerService", BindingFlags.NonPublic | BindingFlags.Static)!
            .Invoke(null, new object[] { builder.Services });
        await using var app = builder.Build();
        app.MapControllers();

        var descriptions = app.Services.GetRequiredService<IApiDescriptionGroupCollectionProvider>()
            .ApiDescriptionGroups.Items.SelectMany(group => group.Items).ToArray();
        var conflicts = descriptions.GroupBy(description => new
            {
                description.HttpMethod,
                Path = description.RelativePath?.Split('?')[0]
            })
            .Where(group => group.Count() > 1).ToArray();
        Console.WriteLine($"Discovered {descriptions.Length} API descriptions and {conflicts.Length} route conflicts.");
        foreach (var conflict in conflicts)
        {
            Console.WriteLine($"CONFLICT: {conflict.Key.HttpMethod} {conflict.Key.Path}");
            foreach (var action in conflict)
                Console.WriteLine("  " + action.ActionDescriptor.DisplayName);
        }

        var document = app.Services.GetRequiredService<ISwaggerProvider>().GetSwagger("v1");
        if (conflicts.Length > 0)
            throw new InvalidOperationException("Duplicate API routes were found.");
        foreach (string route in new[] { "summary", "routes", "users", "slowest", "top-users", "slow-routes", "error-rates" })
        {
            if (descriptions.Count(description => description.HttpMethod == "GET" && description.RelativePath == $"v1/logging/http-requests/{route}") != 1)
                throw new InvalidOperationException($"Missing or ambiguous HTTP report route: {route}");
        }
        Console.WriteLine($"PASS: {descriptions.Length} API descriptions have unique method/path pairs.");
        Console.WriteLine($"PASS: Swagger v1 generated with {document.Paths.Count} paths.");
    }

    [Xunit.Fact]
    public async Task LegacySerilogErrorCorrelation()
    {
        DashboardEventSink sink = new();
        using Logger logger = new LoggerConfiguration().MinimumLevel.Error().Enrich.FromLogContext().WriteTo.Sink(sink).CreateLogger();
        using SerilogLoggerFactory factory = new(logger);
        Microsoft.Extensions.Logging.ILogger<HttpRequestLoggingMiddleware> requestLogger = Microsoft.Extensions.Logging.LoggerFactoryExtensions.CreateLogger<HttpRequestLoggingMiddleware>(factory);
        HttpRequestMetricsBuffer buffer = new(10);
        HttpRequestLoggingMiddleware middleware = new(context => Task.CompletedTask, requestLogger, new ConfigurationBuilder().Build(), buffer);
        DefaultHttpContext success = new();
        success.Request.Method = "GET";
        await middleware.InvokeAsync(success);
        DefaultHttpContext failure = new();
        failure.Request.Method = "GET";
        failure.Response.StatusCode = 500;
        await middleware.InvokeAsync(failure);
        LogEvent entry = Xunit.Assert.Single(sink.Events);
        Xunit.Assert.Equal(LogEventLevel.Error, entry.Level);
        Xunit.Assert.True(buffer.Reader.TryRead(out HttpRequestMetric? metricSuccess));
        Xunit.Assert.True(buffer.Reader.TryRead(out HttpRequestMetric? metricFailure));
        Xunit.Assert.Equal((short)200, metricSuccess!.StatusCode);
        Xunit.Assert.Equal((short)500, metricFailure!.StatusCode);
        Xunit.Assert.Equal(metricFailure.CorrelationId, Xunit.Assert.IsType<ScalarValue>(entry.Properties["MetricCorrelationId"]).Value);
        Xunit.Assert.Equal("HTTP {RequestMethod} {RouteTemplate} completed {StatusCode} in {ElapsedMilliseconds} ms; TraceId {TraceId}; UserId {UserId}", entry.MessageTemplate.Text);
    }

    [Xunit.Fact]
    public async Task DashboardRoleAndDispatch()
    {
        DashboardProbe probe = new();
        IConfiguration configuration = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["ApiSettings:AdminRoleName"] = "TestAdmin"
        }).Build();
        HttpRequestDashboardController controller = new(probe, configuration)
        {
            ControllerContext = new ControllerContext { HttpContext = new DefaultHttpContext() }
        };
        HttpRequestReportInput input = new() { FromDate = "1405/01/01", ToDate = "1405/01/02", PageSize = 10 };
        using CancellationTokenSource cancellation = new();
        foreach ((Func<HttpRequestReportInput, CancellationToken, Task<IActionResult>> action, HttpRequestReportKind kind) in new (Func<HttpRequestReportInput, CancellationToken, Task<IActionResult>>, HttpRequestReportKind)[]
        {
            (controller.TopUsers, HttpRequestReportKind.TopUsers),
            (controller.SlowRoutes, HttpRequestReportKind.SlowRoutes),
            (controller.ErrorRates, HttpRequestReportKind.ErrorRates)
        })
        {
            controller.HttpContext.User = new ClaimsPrincipal(new ClaimsIdentity(new[] { new Claim(ClaimTypes.Role, "OrdinaryUser") }, "test"));
            int calls = probe.Calls;
            Xunit.Assert.IsType<ForbidResult>(await action(input, cancellation.Token));
            Xunit.Assert.Equal(calls, probe.Calls);
            controller.HttpContext.User = new ClaimsPrincipal(new ClaimsIdentity(new[] { new Claim(ClaimTypes.Role, "TestAdmin") }, "test"));
            Xunit.Assert.IsType<OkObjectResult>(await action(input, cancellation.Token));
            Xunit.Assert.Equal(calls + 1, probe.Calls);
            Xunit.Assert.Equal(kind, probe.Kind);
            Xunit.Assert.Same(input, probe.Input);
            Xunit.Assert.Equal(cancellation.Token, probe.Token);
        }
    }
}

internal sealed class DashboardEventSink : ILogEventSink
{
    public List<LogEvent> Events { get; } = new();
    public void Emit(LogEvent logEvent) => Events.Add(logEvent);
}

internal sealed class DashboardProbe : IHttpLogQueriesService
{
    public int Calls { get; private set; }
    public HttpRequestReportInput? Input { get; private set; }
    public HttpRequestReportKind Kind { get; private set; }
    public CancellationToken Token { get; private set; }
    public Task<IEnumerable<HttpRequestReportOutput>> HttpRequestReportAsync(HttpRequestReportInput input, HttpRequestReportKind kind, CancellationToken cancellationToken)
    {
        Calls++; Input = input; Kind = kind; Token = cancellationToken;
        return Task.FromResult<IEnumerable<HttpRequestReportOutput>>(Array.Empty<HttpRequestReportOutput>());
    }

    public Task<HttpErrorLogDetailOutput?> HttpErrorLogGetDetail(long id, CancellationToken cancellationToken) => throw new NotSupportedException();
    public Task<IEnumerable<HttpErrorLogOutput>> HttpErrorLogAsync(HttpErrorLogInput input, CancellationToken cancellationToken) => throw new NotSupportedException();
}
