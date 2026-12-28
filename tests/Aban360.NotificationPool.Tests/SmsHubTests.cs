using System.Net;
using System.Text.Json;
using Aban360.Common.Literals;
using Aban360.NotificationPool.Application.Features.Sms;
using Aban360.NotificationPool.Domain.Features.Sms;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Xunit;

public sealed class SmsHubTests
{
    private readonly RecordingClientFactory _factory = new();
    private readonly FailureLogger _logger = new();
    private readonly SmsOldHandler _handler;
    private readonly Guid _id = Guid.NewGuid();
    private const string Mobile = "09135123456";
    private const string Text = "private sms";

    public SmsHubTests()
    {
        _handler = new SmsOldHandler(_factory, Options.Create(new SmsOptions { Sender = "4040", ApiKey = "private-key" }), _logger);
    }

    [Theory]
    [InlineData(400)]
    [InlineData(401)]
    [InlineData(403)]
    [InlineData(404)]
    [InlineData(409)]
    [InlineData(500)]
    [InlineData(200)]
    public async Task Failure(int status)
    {
        _factory.ResponseStatus = (HttpStatusCode)status;
        _factory.Body = """{"success":false,"code":"sending.recipient_invalid","message":"شماره گیرنده نامعتبر است.","meta":{"traceId":"trace-123"},"data":"private-key"}""";
        HttpRequestException error = await Assert.ThrowsAsync<HttpRequestException>(() => _handler.SendNew(Mobile, Text, _id));
        Assert.Equal(_factory.ResponseStatus, error.StatusCode);
        using JsonDocument doc = JsonDocument.Parse(_factory.Requests.Single().Body!);
        string batch = doc.RootElement.GetProperty("clientBatchId").GetString()!;
        foreach (string part in new[] { $"HTTP {status}", "sending.recipient_invalid", "شماره گیرنده نامعتبر است.", "trace-123",
            _id.ToString(), batch, "MessageTypeId=4", "SenderLine=4040", "091******56" })
            Assert.Contains(part, error.Message);
        Assert.Equal(error.Message, _logger.Last);
        AssertSafe(error.ToString());
    }

    [Theory]
    [InlineData("")]
    [InlineData("<html>private-key</html>")]
    [InlineData("{")]
    [InlineData("""{"message":"password=private-key","meta":{"traceId":"Bearer secret"}}""")]
    [InlineData("""{"message":"token: sensitive-value"}""")]
    [InlineData("""{"message":"private sms"}""")]
    [InlineData("""{"message":"invalid recipient 09135123456"}""")]
    [InlineData("[]")]
    [InlineData("""{"code":"private-key","message":"private sms 09135123456","meta":{"traceId":"Bearer secret"}}""")]
    public async Task UnsafeBody(string body)
    {
        _factory.ResponseStatus = HttpStatusCode.BadRequest;
        _factory.Body = body;
        HttpRequestException error = await Assert.ThrowsAsync<HttpRequestException>(() => _handler.SendNew(Mobile, Text, _id));
        Assert.Contains("HTTP 400", error.Message);
        Assert.Equal(error.Message, _logger.Last);
        AssertSafe(error.ToString());
    }

    [Theory]
    [InlineData("۰۹۱۳۵۱۲۳۴۵۶", Mobile)]
    [InlineData(" ٩١٣ ٥١٢٣٤٥٦ ", Mobile)]
    [InlineData("9135123456", Mobile)]
    [InlineData(Mobile, Mobile)]
    [InlineData("+989135123456", "989135123456")]
    [InlineData("989135123456", "989135123456")]
    public async Task Valid(string input, string expected)
    {
        _factory.Body = """{"success":true}""";
        string text = new('a', 1800);
        await _handler.Send(input, text, Guid.Empty, SmsMessageType.Otp);
        using JsonDocument doc = JsonDocument.Parse(_factory.Requests.Single().Body!);
        JsonElement sms = doc.RootElement.GetProperty("messages")[0];
        Assert.Equal(expected, sms.GetProperty("recipient").GetString());
        Assert.Equal(text, sms.GetProperty("text").GetString());
        Assert.Equal(JsonValueKind.Null, sms.GetProperty("clientCorrelatedId").ValueKind);
        Assert.Null(_logger.Last);
    }

    [Theory]
    [InlineData(null, Text)]
    [InlineData("", Text)]
    [InlineData("   ", Text)]
    [InlineData("08135123456", Text)]
    [InlineData("0913512345x", Text)]
    [InlineData("0913512345", Text)]
    [InlineData(Mobile, null)]
    [InlineData(Mobile, "")]
    [InlineData(Mobile, "  ")]
    public async Task Invalid(string? mobile, string? text)
    {
        ArgumentException error = await Assert.ThrowsAsync<ArgumentException>(() => _handler.SendNew(mobile!, text!, _id));
        Assert.Equal(error.Message, _logger.Last);
        AssertSafe(error.ToString());
        Assert.Empty(_factory.Requests);
    }

    [Fact]
    public async Task Batch()
    {
        SendSmsDataDto[] items = [new(Text, "9135123456", "bill", "pay", _id), new(Text, "+989135123456", null, null)];
        await _handler.Send(items);
        Assert.Empty(_factory.Requests);
        items[1].Text = new string('x', 1801);
        await Assert.ThrowsAsync<ArgumentException>(() => _handler.PostMessages(items, SmsMessageType.WaterBill));
        Assert.Empty(_factory.Requests);
        items[1].Text = Text;
        await _handler.PostMessages(items, SmsMessageType.WaterBill);
        using JsonDocument doc = JsonDocument.Parse(_factory.Requests.Single().Body!);
        JsonElement messages = doc.RootElement.GetProperty("messages");
        Assert.Equal(Mobile, messages[0].GetProperty("recipient").GetString());
        Assert.Equal("bill", messages[0].GetProperty("billId").GetString());
        Assert.Equal("989135123456", messages[1].GetProperty("recipient").GetString());
        Assert.Equal("9135123456", items[0].Recipient);
        _factory.ResponseStatus = HttpStatusCode.Conflict;
        HttpRequestException error = await Assert.ThrowsAsync<HttpRequestException>(() => _handler.PostMessages(items, SmsMessageType.WaterBill));
        Assert.Contains("Count=2", error.Message);
        AssertSafe(error.ToString());
    }

    private static void AssertSafe(string value)
    {
        foreach (string secret in new[] { Mobile, "989135123456", Text, "private-key", "Bearer secret", "sensitive-value" })
            Assert.DoesNotContain(secret, value);
    }

    private sealed class FailureLogger : ILogger<SmsOldHandler>
    {
        public string? Last { get; private set; }
        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;
        public bool IsEnabled(LogLevel logLevel) => true;
        public void Log<TState>(LogLevel level, EventId id, TState state, Exception? ex, Func<TState, Exception?, string> format)
            => Last = format(state, ex);
    }
}
