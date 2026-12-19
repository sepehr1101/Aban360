using System.Threading.Channels;

namespace Aban360.Api.Middleware;

public sealed record HttpRequestMetric(DateTime TimeStamp, Guid? UserId, string RequestMethod,
    string RouteTemplate, short StatusCode, double ElapsedMilliseconds, string TraceId, Guid CorrelationId);

public sealed class HttpRequestMetricsBuffer
{
    private readonly Channel<HttpRequestMetric> _channel;
    private long _dropped;

    public HttpRequestMetricsBuffer() : this(10000) { }

    public HttpRequestMetricsBuffer(int capacity)
    {
        _channel = Channel.CreateBounded<HttpRequestMetric>(new BoundedChannelOptions(capacity)
        {
            SingleReader = true,
            SingleWriter = false,
            FullMode = BoundedChannelFullMode.Wait
        });
    }

    public bool TryEnqueue(HttpRequestMetric metric)
    {
        if (_channel.Writer.TryWrite(metric)) return true;
        Interlocked.Increment(ref _dropped);
        return false;
    }

    public ChannelReader<HttpRequestMetric> Reader => _channel.Reader;
    public long TakeDroppedCount() => Interlocked.Exchange(ref _dropped, 0);
    public void Complete() => _channel.Writer.TryComplete();
}
