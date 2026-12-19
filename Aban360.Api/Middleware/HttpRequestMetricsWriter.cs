using System.Data;
using Microsoft.Data.SqlClient;

namespace Aban360.Api.Middleware;

public sealed class HttpRequestMetricsWriter(HttpRequestMetricsBuffer buffer, IConfiguration configuration,
    ILogger<HttpRequestMetricsWriter> logger) : BackgroundService
{
    private const int BatchSize = 500;

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        try
        {
            while (await buffer.Reader.WaitToReadAsync(stoppingToken))
            {
                List<HttpRequestMetric> batch = new(BatchSize);
                Drain(batch);
                if (batch.Count < BatchSize && !buffer.Reader.Completion.IsCompleted)
                {
                    await Task.Delay(TimeSpan.FromMilliseconds(250), stoppingToken);
                    Drain(batch);
                }
                try
                {
                    if (batch.Count > 0) await WriteBatchAsync(batch, stoppingToken);
                }
                catch (Exception exception) when (!stoppingToken.IsCancellationRequested)
                {
                    // Telemetry must not block or fail business requests. Do not retry an uncertain commit.
                    logger.LogError(exception, "HTTP metrics batch of {Count} records could not be confirmed", batch.Count);
                    await Task.Delay(TimeSpan.FromSeconds(2), stoppingToken);
                }
                ReportDropped();
            }
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested) { }
        finally { ReportDropped(); }
    }

    private void Drain(List<HttpRequestMetric> batch)
    {
        while (batch.Count < BatchSize && buffer.Reader.TryRead(out HttpRequestMetric? metric))
            batch.Add(metric);
    }

    private void ReportDropped()
    {
        long dropped = buffer.TakeDroppedCount();
        if (dropped > 0) logger.LogError("HTTP metrics queue dropped {Count} records", dropped);
    }

    private async Task WriteBatchAsync(List<HttpRequestMetric> batch, CancellationToken cancellationToken)
    {
        using DataTable rows = new();
        rows.Columns.Add("TimeStamp", typeof(DateTime));
        rows.Columns.Add("UserId", typeof(Guid));
        rows.Columns.Add("RequestMethod", typeof(string));
        rows.Columns.Add("RouteTemplate", typeof(string));
        rows.Columns.Add("StatusCode", typeof(short));
        rows.Columns.Add("ElapsedMilliseconds", typeof(double));
        rows.Columns.Add("TraceId", typeof(string));
        rows.Columns.Add("CorrelationId", typeof(Guid));
        foreach (HttpRequestMetric metric in batch)
            rows.Rows.Add(metric.TimeStamp, (object?)metric.UserId ?? DBNull.Value, metric.RequestMethod,
                metric.RouteTemplate, metric.StatusCode, metric.ElapsedMilliseconds, metric.TraceId, metric.CorrelationId);

        string connectionString = configuration.GetConnectionString("DefaultConnection")
            ?? throw new InvalidOperationException("DefaultConnection is not configured.");
        await using SqlConnection connection = new(connectionString);
        await connection.OpenAsync(cancellationToken);
        using SqlBulkCopy bulk = new(connection, SqlBulkCopyOptions.UseInternalTransaction | SqlBulkCopyOptions.CheckConstraints, null)
        {
            DestinationTableName = "[Aban360].[dbo].[HttpRequestMetrics]",
            BulkCopyTimeout = 10,
            BatchSize = BatchSize
        };
        foreach (DataColumn column in rows.Columns) bulk.ColumnMappings.Add(column.ColumnName, column.ColumnName);
        await bulk.WriteToServerAsync(rows, cancellationToken);
    }

    public override async Task StopAsync(CancellationToken cancellationToken)
    {
        // Drain queued data on graceful shutdown, bounded by the host shutdown deadline.
        buffer.Complete();
        try
        {
            if (ExecuteTask is not null) await ExecuteTask.WaitAsync(cancellationToken);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested) { }
        finally { await base.StopAsync(cancellationToken); }
    }
}
