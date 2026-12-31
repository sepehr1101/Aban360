namespace Aban360.SystemPool.Domain.Features.Logging.Dto.Output;

public sealed class HttpRequestReportOutput
{
    public long TotalGroups { get; set; }
    public string? RequestMethod { get; set; }
    public string? RouteTemplate { get; set; }
    public string? UserId { get; set; }
    public string? DisplayName { get; set; }
    public long? ErrorId { get; set; }
    public string? ErrorUserId { get; set; }
    public string? TraceId { get; set; }
    public DateTime? TimeStamp { get; set; }
    public string? TimeStampJalali => LoggingDateTimeFormatter.ToJalali(TimeStamp);
    public int? StatusCode { get; set; }
    public long RequestCount { get; set; }
    public long ServerErrorCount { get; set; }
    public long ClientErrorCount { get; set; }
    public long CancelledRequestCount { get; set; }
    public long ErrorCount => ClientErrorCount + ServerErrorCount;
    public long CompletedRequestCount => RequestCount - CancelledRequestCount;
    public double ErrorRatePercent => CompletedRequestCount > 0 ? 100.0 * ErrorCount / CompletedRequestCount : 0;
    public double ServerErrorRatePercent => CompletedRequestCount > 0 ? 100.0 * ServerErrorCount / CompletedRequestCount : 0;
    public double AverageMilliseconds { get; set; }
    public double AverageSeconds => AverageMilliseconds / 1000;
    public double MaximumMilliseconds { get; set; }
    public double TotalMilliseconds { get; set; }

    internal HttpRequestReportOutput Copy() => (HttpRequestReportOutput)MemberwiseClone();
}
