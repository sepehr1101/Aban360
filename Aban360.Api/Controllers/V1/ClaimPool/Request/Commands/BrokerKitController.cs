using Aban360.ClaimPool.Application.Features.Request.Services;
using Aban360.ClaimPool.Domain.Features.Request.Dto.Commands;
using Aban360.Common.Categories.ApiResponse;
using Microsoft.AspNetCore.Mvc;

namespace Aban360.Api.Controllers.V1.ClaimPool.Request.Commands
{
    [Route("v1/request")]
    public sealed class BrokerKitController(IBrokerKitUpdateService brokerKitUpdateService) : BaseController
    {
        [HttpPost("broker-kit")]
        [ProducesResponseType(typeof(ApiResponseEnvelope<BrokerKitUpdateDto>), StatusCodes.Status200OK)]
        public async Task<IActionResult> UpdateBrokerKit([FromBody] BrokerKitUpdateInputDto input, CancellationToken cancellationToken)
        {
            await brokerKitUpdateService.UpdateAsync(input.TrackId, input.KitId, CurrentUser, cancellationToken);
            return Ok(new BrokerKitUpdateDto(input.KitId));
        }
    }
}
