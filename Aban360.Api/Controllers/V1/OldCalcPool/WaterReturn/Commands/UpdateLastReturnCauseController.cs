using Aban360.Api.Filters;
using Aban360.Common.Categories.ApiResponse;
using Aban360.OldCalcPool.Application.Features.WaterReturn.Handlers.Commands.Implementations;
using Microsoft.AspNetCore.Mvc;

namespace Aban360.Api.Controllers.V1.OldCalcPool.WaterReturn.Commands;

[Route("v1/water-return")]
public sealed class UpdateLastReturnCauseController(IUpdateLastReturnCauseHandler handler) : BaseController
{
    [HttpPost("update-last-cause")]
    //[TypeFilter(typeof(EndpointAuthorizationFilter))]
    [ProducesResponseType(typeof(ApiResponseEnvelope<UpdatedReturnCause>), StatusCodes.Status200OK)]
    public async Task<IActionResult> Update([FromBody] UpdateLastReturnCauseInput input, CancellationToken token)
        => Ok(await handler.Handle(input, CurrentUser, token));
}
