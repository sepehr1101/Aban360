using Aban360.Common.Literals;
using System.Net;

namespace Aban260.BlobPool.Infrastructure.Features.DmsServices.Implementations
{
    internal static class OpenKmReadErrors
    {
        private const string MissingFolder = "فولدر موردنظر در بایگانی الکترونیک یافت نشد.";

        internal static async Task<string> TryReadBodyAsync(HttpContent content)
        {
            // The old non-200 branch never needed the body. Diagnostic reading must
            // not replace the original HTTP error if that body cannot be obtained.
            using CancellationTokenSource timeout = new(TimeSpan.FromSeconds(2));
            try
            {
                using Stream stream = await content.ReadAsStreamAsync(timeout.Token);
                using StreamReader reader = new(stream);
                char[] prefix = new char[16 * 1024];
                int count = await reader.ReadBlockAsync(prefix.AsMemory(), timeout.Token);
                return new string(prefix, 0, count);
            }
            catch (Exception)
            {
                return string.Empty;
            }
        }

        internal static string GetMessage(HttpStatusCode status, string body, bool isDiscount = false)
        {
            // Authentication and gateway errors take precedence over their response body.
            string? transportError = status switch
            {
                HttpStatusCode.Unauthorized => "احراز هویت سرویس بایگانی الکترونیک ناموفق بود.",
                HttpStatusCode.Forbidden => "سرویس رایاب مجوز دسترسی به مدارک بایگانی الکترونیک را ندارد.",
                HttpStatusCode.TooManyRequests => "تعداد درخواست‌ها به سرویس بایگانی الکترونیک بیش از حد مجاز است.",
                HttpStatusCode.RequestTimeout or HttpStatusCode.GatewayTimeout => "مهلت دریافت پاسخ از سرویس بایگانی الکترونیک به پایان رسید.",
                HttpStatusCode.BadGateway => "درگاه ارتباطی سرویس بایگانی الکترونیک پاسخ معتبری دریافت نکرد.",
                HttpStatusCode.ServiceUnavailable => "سرویس بایگانی الکترونیک موقتاً در دسترس نیست.",
                _ => null
            };
            if (transportError is not null)
                return transportError;

            string? knownError = GetKnownMessage(body);
            if (knownError is not null)
                return knownError == MissingFolder && isDiscount ? ExceptionLiterals.InvalidDiscountFileName : knownError;

            return status switch
            {
                HttpStatusCode.OK => "پاسخ دریافتی از سرویس بایگانی الکترونیک معتبر نیست.",
                HttpStatusCode.BadRequest => "درخواست ارسالی به سرویس بایگانی الکترونیک نامعتبر است.",
                HttpStatusCode.NotFound => "مسیر سرویس یا منبع درخواستی در بایگانی الکترونیک یافت نشد.",
                HttpStatusCode.MethodNotAllowed => "روش فراخوانی سرویس بایگانی الکترونیک پشتیبانی نمی‌شود.",
                HttpStatusCode.Conflict => "تداخل در وضعیت مدارک بایگانی الکترونیک رخ داده است.",
                HttpStatusCode.InternalServerError => "خطای داخلی سرویس بایگانی الکترونیک رخ داده است.",
                _ => $"سرویس بایگانی الکترونیک پاسخ غیرمنتظره‌ای ارسال کرد (HTTP {(int)status})."
            };
        }

        private static string? GetKnownMessage(string body)
        {
            // Error responses from OpenKM may be plain text, XML or an ESB JSON envelope.
            // Never return raw response bodies or stack traces to the client.
            if (Contains(body, "AccessDeniedException"))
                return "سرویس رایاب مجوز دسترسی به مدارک بایگانی الکترونیک را ندارد.";
            if (Contains(body, "LoginException") || Contains(body, "AuthenticationException"))
                return "احراز هویت سرویس بایگانی الکترونیک ناموفق بود.";
            if (Contains(body, "DatabaseException"))
                return "در پایگاه داده سرویس بایگانی الکترونیک خطایی رخ داده است.";
            if (Contains(body, "RepositoryException"))
                return "در مخزن ذخیره‌سازی مدارک بایگانی الکترونیک خطایی رخ داده است.";
            if (Contains(body, "IOException"))
                return "خطایی در خواندن اطلاعات ذخیره‌شده در بایگانی الکترونیک رخ داده است.";
            if (Contains(body, "PathNotFoundException"))
                return MissingFolder;
            if (Contains(body, "ItemExistsException"))
                return "فولدر یا مدرکی با همین نام در بایگانی الکترونیک وجود دارد.";
            if (Contains(body, "LockException"))
                return "مدرک یا فولدر موردنظر در بایگانی الکترونیک قفل شده است.";
            if (Contains(body, "VersionException"))
                return "خطایی در نسخه مدرک بایگانی الکترونیک رخ داده است.";
            return null;
        }

        private static bool Contains(string body, string errorName)
        {
            return body.Contains(errorName, StringComparison.OrdinalIgnoreCase);
        }
    }
}
