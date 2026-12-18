using Aban360.Api.Middleware;
using Aban360.SystemPool.Domain.Features.Logging.Dto.Input;
using Aban360.SystemPool.Domain.Features.Logging.Dto.Output;
using Aban360.SystemPool.Persistence.Features.Logging.Queries.Implementations;
using Aban360.SystemPool.Persistence.Migrations;
using Dapper;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

public sealed class HttpMetricsWriterSqlTests
{
    [DisposableMetricsSqlFact]
    public async Task MigrationAndBatchWriter()
    {
        string connectionString = Environment.GetEnvironmentVariable("ABAN360_HTTP_METRICS_DISPOSABLE_SQL")!;
        SqlConnectionStringBuilder builder = new(connectionString) { InitialCatalog = "master" };
        // A dedicated container is supplied by Run-HttpMetricsDocker.ps1. Never overwrite an existing DB.
        await using (SqlConnection master = new(builder.ConnectionString))
        {
            await master.OpenAsync();
            Assert.Null(await master.QuerySingleOrDefaultAsync<string?>("SELECT name FROM sys.databases WHERE name = 'Aban360'"));
            await master.ExecuteAsync("CREATE DATABASE [Aban360]");
        }
        builder.InitialCatalog = "Aban360";
        await using SqlConnection connection = new(builder.ConnectionString);
        await connection.OpenAsync();
        using Stream script = typeof(_1405_09_27_HttpRequestMetrics).Assembly.GetManifestResourceStream(
            "Aban360.SystemPool.Persistence.Scripts.1405_09_27_HttpRequestMetrics.sql")!;
        using StreamReader reader = new(script);
        string ddl = await reader.ReadToEndAsync();
        await connection.ExecuteAsync(ddl);
        await connection.ExecuteAsync(ddl); // manual script is repeatable
        // Simulate an existing deployment with older data, then upgrade its indexes.
        await connection.ExecuteAsync("""
            INSERT dbo.HttpRequestMetrics (TimeStamp, RequestMethod, RouteTemplate, StatusCode, ElapsedMilliseconds, TraceId, CorrelationId)
            VALUES (DATEADD(day, -40, SYSDATETIME()), N'GET', N'/old', 200, 1, N'old', NEWID());
            """);
        using Stream indexScript = typeof(_1405_09_28_HttpRequestMetricsIndexes).Assembly.GetManifestResourceStream(
            "Aban360.SystemPool.Persistence.Scripts.1405_09_28_HttpRequestMetricsIndexes.sql")!;
        using StreamReader indexReader = new(indexScript);
        string indexDdl = await indexReader.ReadToEndAsync();
        await connection.ExecuteAsync(indexDdl);
        await connection.ExecuteAsync(indexDdl);

        async Task<string[]> IndexKeys(string name) => (await connection.QueryAsync<string>("""
            SELECT c.name FROM sys.indexes i
            JOIN sys.index_columns ic ON i.object_id = ic.object_id AND i.index_id = ic.index_id
            JOIN sys.columns c ON c.object_id = ic.object_id AND c.column_id = ic.column_id
            WHERE i.object_id = OBJECT_ID(N'dbo.HttpRequestMetrics') AND i.name = @name
                AND i.is_disabled = 0 AND ic.key_ordinal > 0 ORDER BY ic.key_ordinal;
            """, new { name })).ToArray();
        async Task<string[]> IndexIncludes(string name) => (await connection.QueryAsync<string>("""
            SELECT c.name FROM sys.indexes i
            JOIN sys.index_columns ic ON i.object_id = ic.object_id AND i.index_id = ic.index_id
            JOIN sys.columns c ON c.object_id = ic.object_id AND c.column_id = ic.column_id
            WHERE i.object_id = OBJECT_ID(N'dbo.HttpRequestMetrics') AND i.name = @name
                AND ic.is_included_column = 1;
            """, new { name })).ToArray();
        Assert.Equal(new[] { "Id" }, await IndexKeys("PK_HttpRequestMetrics"));
        Assert.Equal(new[] { "TimeStamp", "Id" }, await IndexKeys("IX_HttpRequestMetrics_TimeStamp_Id"));
        Assert.Equal(new[] { "TimeStamp" }, await IndexKeys("IX_HttpRequestMetrics_TimeStamp_Stats"));
        Assert.Equal(new[] { "UserId", "TimeStamp" }, await IndexKeys("IX_HttpRequestMetrics_UserId_TimeStamp"));
        Assert.Equal(1, await connection.QuerySingleAsync<int>("""
            SELECT COUNT(*) FROM sys.indexes WHERE object_id = OBJECT_ID(N'dbo.HttpRequestMetrics')
                AND name = N'IX_HttpRequestMetrics_TimeStamp_Id' AND type = 1 AND is_unique = 1 AND is_disabled = 0;
            """));
        Assert.Equal(2, await connection.QuerySingleAsync<int>("""
            SELECT COUNT(*) FROM sys.indexes WHERE object_id = OBJECT_ID(N'dbo.HttpRequestMetrics')
                AND name IN (N'IX_HttpRequestMetrics_TimeStamp_Stats', N'IX_HttpRequestMetrics_UserId_TimeStamp')
                AND type = 2 AND is_disabled = 0;
            """));
        Assert.Equal(new[] { "ElapsedMilliseconds", "StatusCode", "UserId" }, (await IndexIncludes("IX_HttpRequestMetrics_TimeStamp_Stats")).Order().ToArray());
        Assert.Equal(new[] { "ElapsedMilliseconds", "StatusCode" }, (await IndexIncludes("IX_HttpRequestMetrics_UserId_TimeStamp")).Order().ToArray());
        Assert.Equal(1L, await connection.QuerySingleAsync<long>("SELECT COUNT_BIG(*) FROM dbo.HttpRequestMetrics"));
        HttpRequestMetricsBuffer buffer = new(20);
        IConfiguration configuration = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["ConnectionStrings:DefaultConnection"] = builder.ConnectionString
        }).Build();
        using HttpRequestMetricsWriter writer = new(buffer, configuration, NullLogger<HttpRequestMetricsWriter>.Instance);
        Guid correlation = Guid.NewGuid();
        Guid userId = Guid.NewGuid();
        Assert.True(buffer.TryEnqueue(new HttpRequestMetric(DateTime.Now, userId, "GET", "/sample/{id}", 200, 125, "trace", correlation)));
        Assert.True(buffer.TryEnqueue(new HttpRequestMetric(DateTime.Now, null, "GET", "/sample/{id}", 500, 300, "trace2", Guid.NewGuid())));
        await writer.StartAsync(default);
        using CancellationTokenSource deadline = new(TimeSpan.FromSeconds(30));
        await writer.StopAsync(deadline.Token);
        Assert.Equal(3L, await connection.QuerySingleAsync<long>("SELECT COUNT_BIG(*) FROM dbo.HttpRequestMetrics"));
        Assert.Equal(userId, await connection.QuerySingleAsync<Guid>("SELECT UserId FROM dbo.HttpRequestMetrics WHERE CorrelationId = @correlation", new { correlation }));
        Assert.Equal(1L, await connection.QuerySingleAsync<long>("SELECT COUNT_BIG(*) FROM dbo.HttpRequestMetrics WHERE UserId IS NULL AND StatusCode = 500"));
        // Exercise the real repository and its typed GUID parameter on the indexed table.
        HttpRequestReportQueryService reports = new(configuration);
        DateTime from = DateTime.Now.AddMinutes(-5), to = DateTime.Now.AddMinutes(5);
        HttpRequestReportInput input = new() { UserId = userId.ToString(), PageSize = 1 };
        HttpRequestReportOutput summary = (await reports.Get(from, to, input, HttpRequestReportKind.Summary, default)).Single();
        Assert.Equal(1L, summary.RequestCount);
        Assert.Equal(125.0, summary.AverageMilliseconds);
        input.UserId += "extra";
        Assert.Equal(0L, (await reports.Get(from, to, input, HttpRequestReportKind.Summary, default)).Single().RequestCount);
    }
}

public sealed class DisposableMetricsSqlFactAttribute : FactAttribute
{
    public DisposableMetricsSqlFactAttribute()
    {
        if (string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("ABAN360_HTTP_METRICS_DISPOSABLE_SQL")))
            Skip = "Use Run-HttpMetricsDocker.ps1 to provision a disposable SQL Server.";
    }
}
