using System.Globalization;
using System.Net.Http.Json;
using Aban360.Common.Literals;
using Aban360.NotificationPool.Application.Features.Sms;
using Aban360.ReportPool.Application.Features.BuiltsIns.Sms.Handlers.Contracts;
using Aban360.ReportPool.Domain.Features.BuiltIns.Sms.Inputs;
using Aban360.ReportPool.Domain.Features.BuiltIns.Sms.Outputs;
using DNTPersianUtils.Core;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.Extensions.Options;

namespace Aban360.Api.Services;

internal sealed class SmsHubHistoryClient(IHttpClientFactory httpClientFactory, IOptions<SmsOptions> options)
    : ISmsHubHistoryClient
{
    private static readonly TimeZoneInfo IranTimeZone = TimeZoneInfo.FindSystemTimeZoneById("Asia/Tehran");

    public async Task<IReadOnlyList<SendSmsToMobileDataOutputDto>> Get(
        SendSmsToMobileInputDto input, CancellationToken cancellationToken)
    {
        DateOnly from = input.FromDateJalali.ToGregorianDateOnly()!.Value;
        DateOnly to = input.ToDateJalali.ToGregorianDateOnly()!.Value;
        // SmsHub accepts UTC calendar dates expressed in Jalali. Filter the overlapping days in Iran time.
        DateTime fromUtc = TimeZoneInfo.ConvertTimeToUtc(from.ToDateTime(TimeOnly.MinValue), IranTimeZone);
        DateTime toUtc = TimeZoneInfo.ConvertTimeToUtc(to.ToDateTime(TimeOnly.MaxValue), IranTimeZone);
        Dictionary<string, string?> query = new()
        {
            ["mobileNumber"] = input.Mobile,
            ["fromJalali"] = fromUtc.ToPersianDateTimeString("yyyy/MM/dd", false),
            ["toJalali"] = toUtc.ToPersianDateTimeString("yyyy/MM/dd", false)
        };

        using HttpClient client = CreateSmsClient();
        List<SendSmsToMobileDataOutputDto> messages = [];
        MessageCursor? cursor = null;
        do
        {
            if (cursor is not null)
            {
                query["beforeDate"] = cursor.SubmitDateJalali;
                query["beforeId"] = cursor.Id.ToString(CultureInfo.InvariantCulture);
            }

            using HttpRequestMessage request = new(HttpMethod.Get, QueryHelpers.AddQueryString("messages", query));
            request.Headers.Add("X-Api-Key", options.Value.ApiKey);
            using HttpResponseMessage response = await client.SendAsync(request, cancellationToken);
            response.EnsureSuccessStatusCode();
            MessageEnvelope? envelope = await response.Content.ReadFromJsonAsync<MessageEnvelope>(cancellationToken);
            if (envelope is not { Success: true, Data.Items: not null })
                throw new HttpRequestException("SmsHub returned an invalid message history response.");

            foreach (MessageRow message in envelope.Data.Items)
            {
                DateTime localTime = TimeZoneInfo.ConvertTime(message.SubmittedAtUtc, IranTimeZone).DateTime;
                DateOnly localDate = DateOnly.FromDateTime(localTime);
                if (localDate < from || localDate > to)
                    continue;

                messages.Add(new SendSmsToMobileDataOutputDto
                {
                    Text = message.Body ?? string.Empty,
                    SendDate = localTime.ToPersianDateTimeString("yyyy/MM/dd", false),
                    SendTime = localTime.ToString("HH:mm:ss", CultureInfo.InvariantCulture),
                    FinalDeliveryStateTitle = message.DeliveryStatus switch
                    {
                        1 => "در انتظار",
                        2 => "تحویل‌شده",
                        3 => "تحویل‌نشده",
                        4 => "منقضی‌شده",
                        _ => "نامشخص"
                    }
                });
            }

            MessageCursor? next = envelope.Data.Next;
            if (next is not null && cursor is not null)
            {
                int dateOrder = string.CompareOrdinal(next.SubmitDateJalali, cursor.SubmitDateJalali);
                if (dateOrder > 0 || (dateOrder == 0 && next.Id >= cursor.Id))
                    throw new HttpRequestException("SmsHub returned an invalid message history cursor.");
            }
            cursor = next;
        } while (cursor is not null);

        return messages;
    }

    private HttpClient CreateSmsClient()
    {
        try
        {
            return httpClientFactory.CreateClient(HttpClientNames.Sms);
        }
        catch (InvalidOperationException exception)
        {
            throw new HttpRequestException("SmsHub HTTP client configuration is invalid.", exception);
        }
    }

    private sealed record MessageEnvelope(bool Success, MessagePage? Data);
    private sealed record MessagePage(IReadOnlyList<MessageRow> Items, MessageCursor? Next);
    private sealed record MessageCursor(string SubmitDateJalali, long Id);
    private sealed record MessageRow(DateTimeOffset SubmittedAtUtc, string? Body, byte DeliveryStatus);
}
