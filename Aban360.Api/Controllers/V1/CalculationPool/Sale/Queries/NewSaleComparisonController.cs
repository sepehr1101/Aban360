using Aban360.CalculationPool.Application.Features.Sale.Services;
using Aban360.CalculationPool.Domain.Features.Sale.Dto.Input;
using Aban360.CalculationPool.Domain.Features.Sale.Dto.Output;
using Aban360.Common.Categories.ApiResponse;
using Microsoft.AspNetCore.Mvc;

namespace Aban360.Api.Controllers.V1.CalculationPool.Sale.Queries;

[Route("v1/sale")]
public sealed class NewSaleComparisonController(INewSaleComparisonService comparisonService) : BaseController
{
    [HttpPost("compare-issued")]
    [ProducesResponseType(typeof(ApiResponseEnvelope<NewSaleComparisonOutputDto>), StatusCodes.Status200OK)]
    public async Task<IActionResult> Compare([FromBody] NewSaleComparisonInputDto input, CancellationToken cancellationToken)
    {
        NewSaleComparisonOutputDto result = await comparisonService.CompareAsync(input, CurrentUser, cancellationToken);
        return Ok(result);
    }
}
