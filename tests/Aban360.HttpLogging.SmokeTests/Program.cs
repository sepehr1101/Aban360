using System.Diagnostics;
using System.Security.Claims;
using System.Text.Json;
using Aban360.Api.Middleware;
using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.Routing;
using Microsoft.AspNetCore.Routing.Patterns;

public sealed class ExistingScenariosTests
{
    [Xunit.Fact]
    public Task ExistingScenarios() => Main([]);

    internal static async Task Main(string[] args)
    {

        await Check("success and privacy", async () =>
        {
            var context = Context();
            context.Request.QueryString = new QueryString("?password=SECRET");
            context.Request.Headers.Authorization = "Bearer SECRET";
            context.Request.Headers.Cookie = "SECRET";
            context.Request.Body = new MemoryStream("SECRET"u8.ToArray());
            context.User = new ClaimsPrincipal(new ClaimsIdentity(new[] { new Claim(ClaimTypes.NameIdentifier, "42") }, "test"));
            using var activity = new Activity("request").Start();
            var log = await Run(context, c => { c.Response.StatusCode = 201; return Task.CompletedTask; });
            Assert(log.Events.Count == 1 && log.Events[0].Level == LogLevel.Information);
            Assert(Equals(log.Events[0].Fields["RouteTemplate"], "/users/{id}"));
            Assert(Equals(log.Events[0].Fields["StatusCode"], 201));
            Assert(Equals(log.Events[0].Fields["UserId"], "42"));
            Assert(Equals(log.Events[0].Fields["TraceId"], activity.TraceId.ToString()));
            Assert(!log.Events[0].Text.Contains("SECRET"));
            Assert(context.Request.Body.Position == 0);
        });
        await Check("handled server error", async () =>
        {
            var error = new InvalidOperationException("Server failure");
            var log = await Run(Context(), c =>
            {
                c.Features.Set<IExceptionHandlerFeature>(new ExceptionHandlerFeature { Error = error });
                c.Response.StatusCode = 500;
                return Task.CompletedTask;
            });
            Assert(log.Events.Single().Level == LogLevel.Error);
            Assert(ReferenceEquals(log.Events[0].Exception, error));
        });
        await Check("client errors are logged at error level", async () =>
        {
            foreach (var status in new[] { 400, 401, 403, 404, 429, 499 })
            {
                var context = Context();
                if (status == 404)
                    context.SetEndpoint(null);

                var log = await Run(context, c => { c.Response.StatusCode = status; return Task.CompletedTask; });
                var entry = log.Events.Single();
                Assert(entry.Level == LogLevel.Error);
                Assert(Equals(entry.Fields["StatusCode"], status));
                if (status == 404)
                    Assert(Equals(entry.Fields["RouteTemplate"], "<unmatched>"));
            }
        });
        await Check("slow request", async () =>
        {
            var log = await Run(Context(), _ => Task.Delay(30), "1");
            Assert(log.Events.Single().Level == LogLevel.Warning);
        });
        await Check("exception propagates and logs once", async () =>
        {
            var log = new CaptureLogger();
            var error = new InvalidOperationException("SECRET");
            try
            {
                await new HttpRequestLoggingMiddleware(_ => throw error, log, Config()).InvokeAsync(Context());
                throw new Exception("Exception was swallowed");
            }
            catch (InvalidOperationException caught) when (ReferenceEquals(error, caught)) { }
            Assert(log.Events.Count == 1 && log.Events[0].Level == LogLevel.Error);
            Assert(ReferenceEquals(log.Events[0].Exception, error));
            Assert(!log.Events[0].Text.Contains("SECRET"));
        });
        await Check("health exclusions", async () =>
        {
            foreach (var path in new[] { "/healthz", "/health/live", "/health/ready" })
            {
                var context = Context();
                context.Request.Path = path;
                var called = false;
                var log = await Run(context, _ => { called = true; return Task.CompletedTask; });
                Assert(called && log.Events.Count == 0);
            }
        });
        await Check("unmatched route and anonymous identity", async () =>
        {
            var context = Context();
            context.SetEndpoint(null);
            context.User = new ClaimsPrincipal(new ClaimsIdentity(new[] { new Claim(ClaimTypes.NameIdentifier, "untrusted") }));
            var log = await Run(context, _ => Task.CompletedTask);
            Assert(Equals(log.Events.Single().Fields["RouteTemplate"], "<unmatched>"));
            Assert(log.Events[0].Fields["UserId"] is null);
            Assert(Equals(log.Events[0].Fields["TraceId"], context.TraceIdentifier));
            Assert(!log.Events[0].Text.Contains("SECRET"));
        });
        await Check("invalid threshold falls back safely", async () =>
        {
            var log = await Run(Context(), _ => Task.CompletedTask, "invalid");
            Assert(log.Events.Single().Level == LogLevel.Information);
        });
        await Check("client cancellation is not a server failure", async () =>
        {
            var context = Context();
            using var source = new CancellationTokenSource();
            source.Cancel();
            context.RequestAborted = source.Token;
            var log = new CaptureLogger();
            HttpRequestMetricsBuffer metrics = new(1);
            try
            {
                await new HttpRequestLoggingMiddleware(_ => throw new OperationCanceledException(source.Token), log, Config(), metrics).InvokeAsync(context);
                throw new Exception("Cancellation swallowed");
            }
            catch (OperationCanceledException) { }
            Assert(log.Events.Single().Level == LogLevel.Warning);
            Assert(Equals(log.Events[0].Fields["StatusCode"], 499));
            Assert(metrics.Reader.TryRead(out HttpRequestMetric? cancelled) && cancelled.StatusCode == 499);
            Assert(log.LastCorrelationId is null);
        });
        // Check the shipped configuration as well as the middleware levels above.
        DirectoryInfo? root = new(AppContext.BaseDirectory);
        while (root is not null && !File.Exists(Path.Combine(root.FullName, "Aban360.Api", "appsettings.json")))
            root = root.Parent;
        Assert(root is not null);
        using JsonDocument appsettings = JsonDocument.Parse(File.ReadAllText(Path.Combine(root!.FullName, "Aban360.Api", "appsettings.json")),
            new JsonDocumentOptions { CommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true });
        JsonElement levels = appsettings.RootElement.GetProperty("Serilog").GetProperty("MinimumLevel");
        Assert(levels.GetString() == "Error");
        await Check("independent metrics, correlation and bounded queue", async () =>
        {
            HttpRequestMetricsBuffer metrics = new(2);
            CaptureLogger log = new();
            Guid userId = Guid.NewGuid();
            DefaultHttpContext context = Context();
            context.User = new ClaimsPrincipal(new ClaimsIdentity(new[] { new Claim(ClaimTypes.NameIdentifier, userId.ToString()) }, "test"));
            await new HttpRequestLoggingMiddleware(c => { c.Response.StatusCode = 201; return Task.CompletedTask; }, log, Config(), metrics).InvokeAsync(context);
            await new HttpRequestLoggingMiddleware(c => { c.Response.StatusCode = 400; return Task.CompletedTask; }, log, Config(), metrics).InvokeAsync(context);
            await new HttpRequestLoggingMiddleware(c => { c.Response.StatusCode = 200; return Task.CompletedTask; }, log, Config(), metrics).InvokeAsync(context);
            Assert(metrics.TakeDroppedCount() == 1 && metrics.TakeDroppedCount() == 0);
            Assert(metrics.Reader.TryRead(out HttpRequestMetric? success) && success.UserId == userId
                && success.StatusCode == 201 && success.RouteTemplate == "/users/{id}");
            Assert(metrics.Reader.TryRead(out HttpRequestMetric? error) && error.StatusCode == 400 && error.CorrelationId != success!.CorrelationId);
            Assert(log.Events[1].Level == LogLevel.Error && Equals(log.LastCorrelationId, error!.CorrelationId));
            metrics.Complete();
            Assert(await metrics.Reader.WaitToReadAsync() == false);
        });
        Console.WriteLine("HTTP logging, independent metrics buffer and shipped Serilog configuration checks passed.");

        static DefaultHttpContext Context()
        {
            var context = new DefaultHttpContext();
            context.Request.Method = "GET";
            context.Request.Path = "/users/SECRET";
            context.SetEndpoint(new RouteEndpoint(_ => Task.CompletedTask,
                RoutePatternFactory.Parse("/users/{id}"), 0, EndpointMetadataCollection.Empty, "test"));
            return context;
        }
        static IConfiguration Config(string threshold = "2000") => new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?> { ["HttpRequestLogging:SlowRequestMilliseconds"] = threshold }).Build();
        static async Task<CaptureLogger> Run(HttpContext context, RequestDelegate next, string threshold = "2000")
        {
            var log = new CaptureLogger();
            await new HttpRequestLoggingMiddleware(next, log, Config(threshold)).InvokeAsync(context);
            return log;
        }
        static void Assert(bool condition) { if (!condition) throw new Exception("Assertion failed"); }
        static async Task Check(string name, Func<Task> test) { await test(); Console.WriteLine($"PASS: {name}"); }
    }
}

sealed class CaptureLogger : ILogger<HttpRequestLoggingMiddleware>
{
    public List<(LogLevel Level, Dictionary<string, object?> Fields, string Text, Exception? Exception)> Events { get; } = new();
    public object? LastCorrelationId { get; private set; }
    public IDisposable? BeginScope<TState>(TState state) where TState : notnull
    {
        if (state is Dictionary<string, object> values && values.TryGetValue("MetricCorrelationId", out object? id)) LastCorrelationId = id;
        return null;
    }
    public bool IsEnabled(LogLevel level) => true;
    public void Log<TState>(LogLevel level, EventId id, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
        => Events.Add((level, ((IEnumerable<KeyValuePair<string, object?>>)state!).ToDictionary(p => p.Key, p => p.Value), formatter(state, exception), exception));
}
