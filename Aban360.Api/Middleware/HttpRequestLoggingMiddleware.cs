using System.Diagnostics;
using System.Globalization;
using System.Security.Claims;
using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.Routing;

namespace Aban360.Api.Middleware;

public sealed class HttpRequestLoggingMiddleware
{
    private readonly RequestDelegate _next;
    private readonly ILogger<HttpRequestLoggingMiddleware> _logger;
    private readonly double _slowMilliseconds;
    private readonly HttpRequestMetricsBuffer? _metrics;

    public HttpRequestLoggingMiddleware(RequestDelegate next,
        ILogger<HttpRequestLoggingMiddleware> logger, IConfiguration configuration, HttpRequestMetricsBuffer? metrics = null)
    {
        _next = next;
        _logger = logger;
        _metrics = metrics;
        _slowMilliseconds = double.TryParse(configuration["HttpRequestLogging:SlowRequestMilliseconds"],
            NumberStyles.Float, CultureInfo.InvariantCulture, out var threshold) ? threshold : 2000;
        if (!double.IsFinite(_slowMilliseconds) || _slowMilliseconds <= 0)
            _slowMilliseconds = 2000;
    }

    public async Task InvokeAsync(HttpContext context)
    {
        if (context.Request.Path.StartsWithSegments("/healthz") ||
            context.Request.Path.StartsWithSegments("/health/live") ||
            context.Request.Path.StartsWithSegments("/health/ready"))
        {
            await _next(context);
            return;
        }

        // Never fall back to a raw path: unmatched URLs can contain sensitive data.
        var route = (context.GetEndpoint() as RouteEndpoint)?.RoutePattern.RawText ?? "<unmatched>";
        var traceId = Activity.Current?.TraceId.ToString() ?? context.TraceIdentifier;
        var started = Stopwatch.GetTimestamp();
        Exception? failure = null;
        var aborted = false;
        try
        {
            await _next(context);
        }
        catch (OperationCanceledException) when (context.RequestAborted.IsCancellationRequested)
        {
            aborted = true;
            throw;
        }
        catch (Exception exception)
        {
            failure = exception;
            throw;
        }
        finally
        {
            var elapsed = Stopwatch.GetElapsedTime(started).TotalMilliseconds;
            var status = aborted ? 499 : failure is not null ? StatusCodes.Status500InternalServerError : context.Response.StatusCode;
            var level = !aborted && status >= StatusCodes.Status400BadRequest ? LogLevel.Error :
                aborted || elapsed >= _slowMilliseconds ? LogLevel.Warning : LogLevel.Information;
            var userId = context.User.Identity?.IsAuthenticated == true
                ? context.User.FindFirstValue(ClaimTypes.NameIdentifier) : null;
            var exception = status >= StatusCodes.Status500InternalServerError
                ? failure ?? context.Features.Get<IExceptionHandlerFeature>()?.Error
                : null;
            Guid correlationId = Guid.NewGuid();
            if (_metrics is not null && status is >= 100 and <= 599)
            {
                Guid? metricUserId = Guid.TryParse(userId, out Guid parsedId) ? parsedId : null;
                _metrics.TryEnqueue(new HttpRequestMetric(DateTime.Now, metricUserId,
                    Limit(context.Request.Method, 64), Limit(route, 2048), (short)status, elapsed,
                    Limit(traceId, 256), correlationId));
            }
            // Existing message template and status/exception behavior remain unchanged.
            // One additive structured property enables exact linking to the legacy error log.
            using IDisposable? scope = status is >= 400 and <= 599 && !aborted && _metrics is not null
                ? _logger.BeginScope(new Dictionary<string, object> { ["MetricCorrelationId"] = correlationId }) : null;
            _logger.Log(level, exception,
                "HTTP {RequestMethod} {RouteTemplate} completed {StatusCode} in {ElapsedMilliseconds} ms; TraceId {TraceId}; UserId {UserId}",
                context.Request.Method, route, status, elapsed, traceId, userId);
        }
    }

    private static string Limit(string value, int maxLength) => value.Length <= maxLength ? value : value[..maxLength];
}
