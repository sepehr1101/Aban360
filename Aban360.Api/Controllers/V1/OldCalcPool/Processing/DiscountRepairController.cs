using Aban360.OldCalcPool.Application.Features.Processing.Services;
using Aban360.OldCalcPool.Domain.Features.Processing.Dto.Commands;
using Aban360.UserPool.Domain.Constants;
using DNTPersianUtils.Core;
using Hangfire;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Aban360.Api.Controllers.V1.OldCalcPool.Processing;

[Route("v1/discount-repair")]
[Authorize(Roles = BaseRoles.Admin)]
public sealed class DiscountRepairController(IDiscountRepairService repair, IBackgroundJobClient jobs) : BaseController
{
    [HttpPost("preview")]
    public async Task<IActionResult> Preview(DiscountRepairRequest request, CancellationToken token)
    {
        if (!IsValidDate(request.FromDate) || !IsValidDate(request.ToDate) ||
            string.CompareOrdinal(request.FromDate, "1405/04/01") < 0 ||
            string.CompareOrdinal(request.FromDate, request.ToDate) > 0 || request.ZoneId is <= 0)
        {
            return ClientError("بازهٔ تاریخ جلالی را از ۱۴۰۵/۰۴/۰۱ به بعد وارد کنید. کد ناحیه در صورت ارسال باید مثبت باشد.");
        }

        Guid runId = await repair.CreatePreview(request, CurrentUser.UserId, token);
        jobs.Enqueue<IDiscountRepairService>(job => job.Preview(runId, CancellationToken.None));
        return Accepted(new { runId });
    }

    [HttpGet("{runId:guid}")]
    public async Task<IActionResult> Get(Guid runId, CancellationToken token)
    {
        DiscountRepairRun? run = await repair.Find(runId, CurrentUser.UserId, token);
        if (run is null)
        {
            return NotFound();
        }
        IEnumerable<DiscountRepairSummary> databases = await repair.GetSummary(runId, token);
        return Ok(new { run, databases });
    }

    [HttpGet("{runId:guid}/items")]
    public async Task<IActionResult> Items(Guid runId, CancellationToken token, long after = 0, int take = 100, string? database = null)
    {
        if (after < 0 || take is < 1 or > 500)
        {
            return ClientError("شناسهٔ شروع باید نامنفی و تعداد ردیف‌های صفحه باید بین ۱ تا ۵۰۰ باشد.");
        }
        if (await repair.Find(runId, CurrentUser.UserId, token) is null)
        {
            return NotFound();
        }
        IReadOnlyList<DiscountRepairItem> items = await repair.ReadItems(runId, after, take, database, token);
        long? nextAfter = items.Count == take ? items[^1].Id : null;
        return Ok(new { items, nextAfter });
    }

    [HttpPost("{runId:guid}/apply")]
    public async Task<IActionResult> Apply(Guid runId, CancellationToken token)
    {
        DiscountRepairRun? run = await repair.Find(runId, CurrentUser.UserId, token);
        if (run is null)
        {
            return NotFound();
        }
        if (run.Status == "Applied")
        {
            return Ok(new { runId, run.Status });
        }
        if (!await repair.Approve(runId, CurrentUser.UserId, token))
        {
            return Conflict(new { runId, run.Status });
        }
        jobs.Enqueue<IDiscountRepairService>(job => job.Apply(runId, CancellationToken.None));
        return Accepted(new { runId });
    }

    [HttpPost("{runId:guid}/restore")]
    public async Task<IActionResult> Restore(Guid runId, [FromQuery] string? database, CancellationToken token)
    {
        DiscountRepairRun? run = await repair.Find(runId, CurrentUser.UserId, token);
        if (run is null)
        {
            return NotFound();
        }
        if (!run.CanRestore)
        {
            return Conflict(new { runId, run.Status });
        }

        string? targetDatabase = null;
        if (database is not null)
        {
            IEnumerable<DiscountRepairSummary> summary = await repair.GetSummary(runId, token);
            targetDatabase = summary.FirstOrDefault(group => string.Equals(group.DatabaseName, database, StringComparison.OrdinalIgnoreCase))?.DatabaseName;
            if (targetDatabase is null)
            {
                return NotFound();
            }
        }
        jobs.Enqueue<IDiscountRepairService>(job => job.Restore(runId, targetDatabase, CancellationToken.None));
        return Accepted(new { runId, database = targetDatabase });
    }

    private static bool IsValidDate(string? value) =>
        value is { Length: 10 } && value[4] == '/' && value[7] == '/' &&
        value.Where((_, index) => index is not (4 or 7)).All(char.IsAsciiDigit) &&
        value.ToGregorianDateOnly().HasValue;
}
