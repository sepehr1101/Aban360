using System.Text.Json;
using System.Text.RegularExpressions;
using Aban360.NotificationPool.Domain.Features.Sms;

namespace Aban360.NotificationPool.Application.Features.Sms;

internal static class SmsHubDiagnostics
{
    internal static string? Validate(string? recipient, string? text)
    {
        if (recipient == null)
            return "شماره گیرنده نامعتبر است.";
        if (string.IsNullOrWhiteSpace(text))
            return "متن پیامک خالی است.";
        return text.Length > 1800 ? "طول متن پیامک بیش از ۱۸۰۰ کاراکتر است." : null;
    }

    internal static string Tracking(string? id) => Guid.TryParse(id, out Guid value) ? value.ToString() : "-";

    internal static string? ReadFailure(HttpResponseMessage response, string body, List<SendSmsDataDto> messages, string key)
    {
        string? fallback = response.IsSuccessStatusCode ? null :
            $"ErrorCode=-, ErrorMessage={(string.IsNullOrWhiteSpace(body) ? "Empty response" : "Non-JSON or unexpected response")}, TraceId=-";
        if (string.IsNullOrWhiteSpace(body))
            return fallback;

        try
        {
            using JsonDocument document = JsonDocument.Parse(body);
            JsonElement root = document.RootElement;
            if (root.ValueKind != JsonValueKind.Object)
                return fallback;
            if (response.IsSuccessStatusCode &&
                (!root.TryGetProperty("success", out JsonElement success) || success.ValueKind != JsonValueKind.False))
                return null;

            root.TryGetProperty("meta", out JsonElement meta);
            return $"ErrorCode={Safe(root, "code")}, ErrorMessage={Safe(root, "message")}, TraceId={Safe(meta, "traceId")}";
        }
        catch (JsonException)
        {
            return fallback;
        }

        string Safe(JsonElement parent, string name)
        {
            if (parent.ValueKind != JsonValueKind.Object || !parent.TryGetProperty(name, out JsonElement field)
                || field.ValueKind != JsonValueKind.String || string.IsNullOrWhiteSpace(field.GetString()))
                return "-";
            string value = field.GetString()!;
            if (value.Length > 512 || value.Any(char.IsControl) ||
                (!string.IsNullOrEmpty(key) && value.Contains(key, StringComparison.Ordinal)) ||
                Regex.IsMatch(value, @"(?i)(?:api[-_ ]?key|password|token|authorization|secret|رمز عبور)\s*[:=]|\bbearer\s+|eyJ[\w-]+\.[\w-]+\.[\w-]+") ||
                messages.Any(m => value.Contains(m.Text.Trim(), StringComparison.Ordinal)))
                return "[redacted]";
            if (name != "message" && !Regex.IsMatch(value, @"\A[a-zA-Z0-9_.:-]+\z"))
                return "[redacted]";
            return Regex.Replace(value, @"(?<!\d)\+?(?:[0۰٠]|[9۹٩][8۸٨])?[9۹٩](?:[\s-]*\d){9}(?!\d)", "***");
        }
    }
}
