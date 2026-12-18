using System.Xml.Linq;
using Aban360.SystemPool.Domain.Features.Logging.Dto.Input;
using Aban360.SystemPool.Domain.Features.Logging.Dto.Output;
using Aban360.SystemPool.Persistence.Features.Logging.Queries.Implementations;
using Dapper;
using Microsoft.Data.SqlClient;
using Xunit;

public sealed class DashboardSqlTests
{
    [DashboardSqlFact]
    public async Task DashboardRankingsOnSqlServer()
    {
        // Explicit opt-in; only local temporary tables are created. No production table is touched.
        string connectionString = Environment.GetEnvironmentVariable("ABAN360_HTTP_REPORT_TEST_SQL")!;

        await using SqlConnection connection = new(connectionString);
        await connection.OpenAsync();
        await connection.ExecuteAsync("""
            CREATE TABLE #HttpLogs (Id bigint IDENTITY(1000,1) PRIMARY KEY, TimeStamp datetime2 NOT NULL,
                MessageTemplate nvarchar(max) NOT NULL, Properties nvarchar(max) NULL,
                Message nvarchar(max) NULL, Level nvarchar(32) NULL, Exception nvarchar(max) NULL);
            CREATE TABLE #HttpMetrics (Id bigint IDENTITY PRIMARY KEY, TimeStamp datetime2 NOT NULL,
                UserId uniqueidentifier NULL, RequestMethod nvarchar(64), RouteTemplate nvarchar(2048),
                StatusCode smallint, ElapsedMilliseconds float, TraceId nvarchar(256), CorrelationId uniqueidentifier);
            CREATE TABLE #HttpUsers (Id uniqueidentifier PRIMARY KEY, DisplayName nvarchar(200));
            """);
        Guid userA = Guid.Parse("11111111-1111-1111-1111-111111111111");
        Guid userB = Guid.Parse("22222222-2222-2222-2222-222222222222");
        await connection.ExecuteAsync("INSERT #HttpUsers VALUES (@userA, N'A'), (@userB, N'B');", new { userA, userB });
        DateTime from = new(2026, 3, 21), to = from.AddDays(1);
        const string template = "HTTP {RequestMethod} {RouteTemplate} completed {StatusCode} in {ElapsedMilliseconds} ms; TraceId {TraceId}; UserId {UserId}";
        async Task Add(string method, string route, Guid? user, int status, int ms, DateTime? timestamp = null)
        {
            Guid correlationId = Guid.NewGuid();
            await connection.ExecuteAsync("INSERT #HttpMetrics VALUES (@timestamp, @user, @method, @route, @status, @ms, 'test', @correlationId)",
                new { timestamp = timestamp ?? from, user, method, route, status, ms, correlationId });
            if (status < 400 || status == 499) return;
            XElement Property(string key, object? value) => new("property", new XAttribute("key", key), value);
            string props = new XElement("properties", Property("RequestMethod", method), Property("RouteTemplate", route),
                Property("UserId", user), Property("StatusCode", status), Property("ElapsedMilliseconds", ms),
                Property("TraceId", "test"), Property("MetricCorrelationId", correlationId)).ToString(SaveOptions.DisableFormatting);
            await connection.ExecuteAsync("INSERT #HttpLogs (TimeStamp, MessageTemplate, Properties, Message, Level, Exception) VALUES (@timestamp, @template, @props, N'HTTP error', N'Error', N'test exception')", new { timestamp = timestamp ?? from, template, props });
        }
        await Add("GET", "/fast", userA, 200, 100);
        await Add("GET", "/fast", userA, 200, 200);
        await Add("GET", "/fast", userA, 500, 300);
        await Add("GET", "/fast", userA, 499, 10000);
        await Add("GET", "/fast", userB, 200, 400);
        await Add("POST", "/slow", userB, 200, 6000);
        await Add("POST", "/slow", userB, 400, 4000);
        await Add("POST", "/slow", null, 200, 5000);
        await Add("GET", "<unmatched>", null, 500, 1000);
        await Add("GET", "/single", null, 500, 2000);
        await Add("GET", "/outside", userA, 500, 99999, to);
        await connection.ExecuteAsync("INSERT #HttpLogs (TimeStamp, MessageTemplate, Properties) VALUES (@from, @template, N'not xml')", new { from, template });

        async Task<HttpRequestReportOutput[]> Read(HttpRequestReportKind kind, int pageSize = 20, int page = 1, string? userId = null, string? routeTemplate = null)
        {
            string sql = HttpRequestReportQueryService.BuildSql(kind, userId is not null, routeTemplate is not null)
                .Replace("[Aban360].dbo.HttpRequestMetrics", "#HttpMetrics", StringComparison.Ordinal)
                .Replace("[Aban360].dbo.Logs", "#HttpLogs", StringComparison.Ordinal)
                .Replace("[Aban360].UserPool.[User]", "#HttpUsers", StringComparison.Ordinal);
            IEnumerable<HttpRequestReportOutput> rows = await connection.QueryAsync<HttpRequestReportOutput>(sql,
                new { from, to, template, pageSize, offset = (long)(page - 1) * pageSize,
                    UserId = Guid.TryParse(userId, out Guid parsedUserId) ? (Guid?)parsedUserId : null, RouteTemplate = routeTemplate });
            return rows.ToArray();
        }

        HttpRequestReportOutput[] users = await Read(HttpRequestReportKind.TopUsers, 1);
        Assert.Single(users);
        Assert.Equal(userA.ToString(), users[0].UserId);
        Assert.Equal("A", users[0].DisplayName);
        Assert.Equal(4L, users[0].RequestCount);
        Assert.Equal(2L, users[0].TotalGroups);
        Assert.Equal(userB.ToString(), (await Read(HttpRequestReportKind.TopUsers, 1, 2)).Single().UserId);
        Assert.Equal(4L, (await Read(HttpRequestReportKind.TopUsers, userId: userA.ToString())).Single().RequestCount);
        Assert.Empty(await Read(HttpRequestReportKind.TopUsers, userId: userA + "extra"));
        Assert.Equal(3L, (await Read(HttpRequestReportKind.Users)).First(row => row.UserId == userB.ToString()).RequestCount);
        Assert.Equal("/fast", (await Read(HttpRequestReportKind.Routes)).First().RouteTemplate);
        HttpRequestReportOutput[] slow = await Read(HttpRequestReportKind.SlowRoutes);
        Assert.Equal(new[] { "/slow", "/single", "/fast" }, slow.Select(row => row.RouteTemplate));
        Assert.Equal(5.0, slow[0].AverageSeconds);
        Assert.Equal(250.0, slow[2].AverageMilliseconds);
        HttpRequestReportOutput[] errors = await Read(HttpRequestReportKind.ErrorRates);
        Assert.Equal(new[] { "/single", "/slow", "/fast" }, errors.Select(row => row.RouteTemplate));
        Assert.Equal(100.0, errors[0].ErrorRatePercent);
        Assert.Equal(25.0, errors[2].ErrorRatePercent);
        Assert.Equal(25.0, errors[2].ServerErrorRatePercent);
        Assert.Equal(1L, errors[2].CancelledRequestCount);
        Assert.Equal(1000L, errors[2].ErrorId); // legacy Logs.Id, never the independent metrics ID
        Assert.Equal("A", errors[2].DisplayName);
        Assert.Equal(499, (await Read(HttpRequestReportKind.Requests, 1)).Single().StatusCode);
        HttpRequestReportOutput summary = (await Read(HttpRequestReportKind.Summary)).Single();
        Assert.Equal(10L, summary.RequestCount);
        Assert.Equal(3L, summary.ServerErrorCount);
        Assert.Equal(1L, summary.ClientErrorCount);
        Assert.Equal(9L, summary.CompletedRequestCount);
        Assert.Single(await Read(HttpRequestReportKind.ErrorRates, routeTemplate: "/fast"));
        Assert.Empty(await Read(HttpRequestReportKind.TopUsers, userId: Guid.Empty.ToString()));
        HttpRequestReportOutput emptySummary = (await Read(HttpRequestReportKind.Summary, userId: Guid.Empty.ToString())).Single();
        Assert.Equal(0L, emptySummary.RequestCount);
        Assert.Equal(0.0, emptySummary.AverageSeconds);

        // Run the unchanged legacy SQL against the separate log source.
        string legacyList = HttpErrorLogQueryService.Sql.Replace("[Aban360].dbo.Logs", "#HttpLogs", StringComparison.Ordinal);
        foreach (int statusCodeFrom in new[] { 400, 500 })
        {
            IEnumerable<HttpErrorLogOutput> legacy = await connection.QueryAsync<HttpErrorLogOutput>(legacyList,
                new { from, toExclusive = to, template, statusCodeFrom, statusCodeToExclusive = statusCodeFrom + 100, pageSize = 20, offset = 0L });
            Assert.Equal(statusCodeFrom == 400 ? 1 : 3, legacy.Count());
            Assert.All(legacy, row => Assert.InRange(row.StatusCode, statusCodeFrom, statusCodeFrom + 99));
        }
        string legacyDetail = HttpErrorLogQueryService.DetailSql.Replace("[Aban360].dbo.Logs", "#HttpLogs", StringComparison.Ordinal);
        HttpErrorLogDetailOutput detail = await connection.QuerySingleAsync<HttpErrorLogDetailOutput>(legacyDetail, new { id = errors[2].ErrorId, template });
        Assert.Equal(500, detail.StatusCode);
        Assert.Equal("test exception", detail.Exception);
    }
}

public sealed class DashboardSqlFactAttribute : FactAttribute
{
    public DashboardSqlFactAttribute()
    {
        if (string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("ABAN360_HTTP_REPORT_TEST_SQL")))
            Skip = "Set ABAN360_HTTP_REPORT_TEST_SQL to a test SQL Server connection string.";
    }
}
