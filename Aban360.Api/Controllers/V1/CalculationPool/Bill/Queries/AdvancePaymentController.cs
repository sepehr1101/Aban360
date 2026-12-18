using Aban360.CalculationPool.Application.Features.Bill.Services;
using Aban360.CalculationPool.Domain.Features.Bill.Dtos.Queries;
using Aban360.Common.Categories.ApiResponse;
using Microsoft.AspNetCore.Mvc;

namespace Aban360.Api.Controllers.V1.CalculationPool.Bill.Queries;

[Route("v1/payment")]
public class AdvancePaymentController(IAdvancePaymentService advancePaymentService) : BaseController
{
    [HttpPost]
    [Route("advance-payment")]
    [ProducesResponseType(typeof(ApiResponseEnvelope<AdvancePaymentOutputDto>), StatusCodes.Status200OK)]
    public async Task<IActionResult> Get([FromBody] AdvancePaymentInputDto input, CancellationToken cancellationToken)
    {
        AdvancePaymentOutputDto result = await advancePaymentService.GetAsync(input, CurrentUser, cancellationToken);
        return Ok(result);
    }
}
