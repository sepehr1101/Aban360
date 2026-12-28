using Aban360.ClaimPool.Application.Features.Land.Services;
using Aban360.Common.Categories.ApiResponse;
using Microsoft.AspNetCore.Mvc;

namespace Aban360.Api.Controllers.V1.ClaimPool.Land.Commands;

[Route("v1/customer")]
public sealed class CustomerVillageController(ICustomerVillageService service) : BaseController
{
    [HttpGet("village")]
    [ProducesResponseType(typeof(ApiResponseEnvelope<CustomerVillageDto>), StatusCodes.Status200OK)]
    public async Task<IActionResult> GetVillage([FromQuery] string billId, CancellationToken cancellationToken)
    {
        return Ok(await service.GetAsync(billId, CurrentUser, cancellationToken));
    }

    [HttpPost("update-village")]
    [ProducesResponseType(typeof(ApiResponseEnvelope<CustomerVillageUpdateDto>), StatusCodes.Status200OK)]
    public async Task<IActionResult> UpdateVillage([FromBody] CustomerVillageUpdateDto input, CancellationToken cancellationToken)
    {
        await service.UpdateAsync(input, CurrentUser, cancellationToken);
        return Ok(input);
    }
}
