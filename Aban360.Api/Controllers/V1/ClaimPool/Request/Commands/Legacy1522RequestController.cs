using Aban360.ClaimPool.Application.Features.Request.Services;
using Aban360.ClaimPool.Domain.Features.Request.Dto.Commands;
using Aban360.Common.Literals;
using Aban360.NotificationPool.Application.Features.Sms;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Aban360.Api.Controllers.V1.ClaimPool.Request.Commands;

[Route("v1/request/legacy-1522")]
[AllowAnonymous]
public sealed class Legacy1522RequestController(ILegacy1522RegistrationService registration, ISmsOldHandler sms,
    IConfiguration configuration, ILogger<Legacy1522RequestController> logger) : BaseController
{
    [HttpPost("set-key2"), HttpPut("set-key2")]
    public Task<IActionResult> SetKey2([FromBody] Legacy1522Input? input, CancellationToken cancellationToken) => Execute(2, input, cancellationToken);

    [HttpPost("set-key3"), HttpPut("set-key3")]
    public Task<IActionResult> SetKey3([FromBody] Legacy1522Input? input, CancellationToken cancellationToken) => Execute(3, input, cancellationToken);

    [HttpPost("set-key4"), HttpPut("set-key4")]
    public Task<IActionResult> SetKey4([FromBody] Legacy1522Input? input, CancellationToken cancellationToken) => Execute(4, input, cancellationToken);

    private async Task<IActionResult> Execute(int key, Legacy1522Input? input, CancellationToken cancellationToken)
    {
        if (!Request.Headers.TryGetValue(LegacyApiKey.HeaderName, out Microsoft.Extensions.Primitives.StringValues apiKey)
            || apiKey.Count != 1 || !string.Equals(apiKey[0], LegacyApiKey.Value, StringComparison.Ordinal))
            return Result(401, "احراز هویت با خطا روبرو شد.");
        // Do not allow this new financial/workflow boundary to be used before its SQL integration tests pass.
        if (!configuration.GetValue<bool>("Legacy1522:Enabled"))
            return Result(503, "ثبت خدمات 1522 در رایاب هنوز فعال نشده است.");
        if (input is null)
            return Result(400, "پارامترهای درخواست معتبر نیستند.");
        try
        {
            Legacy1522Result result = await registration.RegisterLegacy1522Async(key, input, cancellationToken);
            string message = result.Message;
            if (key == 4)
            {
                foreach (Legacy1522Sms notification in result.Messages)
                    await TrySend(notification);
            }
            // After commit, SMS failure must not make the caller retry a successfully registered request.
            if (result.RegistrationSms is not null && !await TrySend(result.RegistrationSms))
            {
                string person = key == 2 ? "متقاضی" : "مشترک";
                message = $"درخواست {person} با موفقیت ثبت شد اما بدلیل بروز خطا در سامانه پیامکی ارسال پیام کوتاه انجام نشد. شماره پیگیری {result.RegisteredTrackNumber}";
            }
            if (key != 4)
            {
                foreach (Legacy1522Sms notification in result.Messages)
                    await TrySend(notification);
            }
            return Result(result.StatusCode, message);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception exception)
        {
            logger.LogError(exception, "Legacy 1522 Key {Key} registration failed.", key);
            return Result(500, "خطای سرور، بنظر شناسه قبض صحیح نمیباشد");
        }
    }

    private async Task<bool> TrySend(Legacy1522Sms notification)
    {
        try
        {
            await sms.SendNew(notification.Mobile, notification.Text, notification.CorrelationId);
            return true;
        }
        catch (Exception exception)
        {
            logger.LogError(exception, "Legacy 1522 SMS failed for correlation {CorrelationId}.", notification.CorrelationId);
            return false;
        }
    }

    private IActionResult Result(int status, string message) => StatusCode(status, new Legacy1522Response(message, status));
}

public sealed record Legacy1522Response(string Message, int ErrorCode);
