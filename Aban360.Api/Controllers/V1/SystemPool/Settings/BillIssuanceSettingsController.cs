using Aban360.Common.ApplicationUser;
using Aban360.Common.Categories.ApiResponse;
using Aban360.SystemPool.Application.Features.Settings.Services;
using Aban360.SystemPool.Domain.Features.Settings.Dto.Input;
using Aban360.SystemPool.Domain.Features.Settings.Dto.Output;
using Microsoft.AspNetCore.Mvc;

namespace Aban360.Api.Controllers.V1.SystemPool.Settings;

[Route("v1/bill-issuance/settings")]
public sealed class BillIssuanceSettingsController(IBillIssuanceSettingsService settingsService) : BaseController
{
    [HttpGet]
    [ProducesResponseType(typeof(ApiResponseEnvelope<BillIssuanceSettings>), StatusCodes.Status200OK)]
    public async Task<IActionResult> Get(CancellationToken cancellationToken)
    {
        if (!CurrentUser.IsAdmin)
        {
            return Unauthorized();
        }

        return Ok(await settingsService.GetAsync(cancellationToken));
    }

    [HttpPut]
    [ProducesResponseType(typeof(ApiResponseEnvelope<BillIssuanceSettings>), StatusCodes.Status200OK)]
    public async Task<IActionResult> Put(BillIssuanceSettingsInput input, CancellationToken cancellationToken)
    {
        IAppUser user = CurrentUser;
        if (!user.IsAdmin)
        {
            return Unauthorized();
        }

        BillIssuanceSettings settings = new(input.EnableSingle!.Value, input.EnableBatch!.Value);
        return Ok(await settingsService.UpdateAsync(settings, user, cancellationToken));
    }
}

