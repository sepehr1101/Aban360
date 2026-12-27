using Aban360.Common.Extensions;
using Microsoft.Extensions.Options;
using Microsoft.Extensions.Logging;
using Aban360.Common.Literals;
using System.Net.Http.Json;
using System.Runtime.InteropServices;
using Aban360.NotificationPool.Domain.Features.Sms;

namespace Aban360.NotificationPool.Application.Features.Sms
{
    public interface ISmsOldHandler
    {
        Task SendNew(string mobile, string text, Guid trackingId);
        Task Send(string mobile, string text, Guid trackingId = default, SmsMessageType messageType = SmsMessageType.Notification);
        Task Send(string mobile, string text, [Optional] Guid trackingId);
        Task Send(IEnumerable<SendSmsDataDto> data, SmsMessageType messageType = SmsMessageType.Notification);
    }

    internal sealed class SmsOldHandler : ISmsOldHandler
    {
        private readonly IHttpClientFactory _httpClientFactory;
        private readonly HttpClient _httpClient;
        private readonly SmsOptions _options;
        private readonly ILogger<SmsOldHandler>? _logger;

        public SmsOldHandler(IHttpClientFactory httpClientFactory, IOptions<SmsOptions> options, ILogger<SmsOldHandler>? logger = null)
        {
            _httpClientFactory = httpClientFactory;
            _httpClientFactory.NotNull(nameof(httpClientFactory));
            _httpClient = httpClientFactory.CreateClient(HttpClientNames.Sms);
            _httpClient.NotNull(nameof(_httpClient));
            _logger = logger;
            _options = options.Value;
            _options.NotNull(nameof(_options));
        }
        public async Task SendNew(string mobile, string text, Guid trackingId)
        {        
            await Send(mobile, text, trackingId, SmsMessageType.Notification);
        }

        public Task Send(string mobile, string text, Guid trackingId = default, SmsMessageType messageType = SmsMessageType.Notification)
        {
            return PostMessages([new SendSmsDataDto(text, mobile, null, null, trackingId)], messageType, single: true);
        }

        public Task Send(IEnumerable<SendSmsDataDto> data, SmsMessageType messageType = SmsMessageType.Notification)
        {
            // Batch delivery remains disabled for production callers.
            return Task.CompletedTask;
        }

        internal async Task PostMessages(IEnumerable<SendSmsDataDto> data, SmsMessageType messageType, bool single = false)
        {
            string batchId = Guid.NewGuid().ToString("N");
            List<SendSmsDataDto> messages = new();
            foreach (SendSmsDataDto item in data)
            {
                string? recipient = SmsRecipient.Normalize(item?.Recipient);
                string? error = SmsHubDiagnostics.Validate(recipient, item?.Text);
                if (error != null || item == null || recipient == null)
                {
                    string detail = $"SmsHubNext validation failed. Index={messages.Count}, ErrorMessage={error}, " +
                        $"TrackingId={SmsHubDiagnostics.Tracking(item?.ClientCorrelatedId)}, ClientBatchId={batchId}, " +
                        $"MessageTypeId={(byte)messageType}, SenderLine={_options.Sender}, Recipient={SmsRecipient.Mask(recipient)}";
                    _logger?.LogError("{SmsFailure}", detail);
                    throw new ArgumentException(detail);
                }
                messages.Add(item with { Recipient = recipient });
            }
            if (messages.Count == 0)
                return;

            using HttpRequestMessage request = new(HttpMethod.Post, "messages");
            request.Headers.Add("X-Api-Key", _options.ApiKey);
            request.Content = JsonContent.Create(new
            {
                senderLine = _options.Sender,
                messageTypeId = (byte)messageType,
                clientBatchId = batchId,
                messages = single
                    ? (object)messages.Select(m => new { m.Recipient, m.Text, m.ClientCorrelatedId })
                    : messages
            });

            using HttpResponseMessage response = await _httpClient.SendAsync(request);
            string body;
            try
            {
                body = await response.Content.ReadAsStringAsync();
            }
            catch (Exception ex) when (!response.IsSuccessStatusCode && ex is InvalidOperationException or IOException or HttpRequestException)
            {
                body = string.Empty;
            }

            string? errorDetail = SmsHubDiagnostics.ReadFailure(response, body, messages, _options.ApiKey);
            if (errorDetail == null)
                return;

            string trackingIds = string.Join(",", messages.Take(3).Select(m => SmsHubDiagnostics.Tracking(m.ClientCorrelatedId)));
            string recipients = string.Join(",", messages.Take(3).Select(m => SmsRecipient.Mask(m.Recipient)));
            string failure = $"SmsHubNext HTTP {(int)response.StatusCode} ({response.StatusCode}), {errorDetail}, " +
                $"TrackingId={trackingIds}, ClientBatchId={batchId}, MessageTypeId={(byte)messageType}, " +
                $"SenderLine={_options.Sender}, Recipient={recipients}, Count={messages.Count}";
            _logger?.LogError("{SmsFailure}", failure);
            throw new HttpRequestException(failure, null, response.StatusCode);
        }

        public async Task Send(string mobile, string text, [Optional] Guid trackingId)
        {
            using HttpClient httpClient = _httpClientFactory.CreateClient("172");

            // Build query string manually
            string encodedMobile = Uri.EscapeDataString(mobile);
            string encodedText = Uri.EscapeDataString(text);
            string url = $"http://172.18.12.14:100/CRM/Sms/SendManual?key=dontYouKnowJesusLovesYouAll&mobile={encodedMobile}&text={encodedText}&trackingId={trackingId}";

            // Send GET request
            using HttpResponseMessage response = await httpClient.GetAsync(url);
            response.EnsureSuccessStatusCode();
        }
    }
}
