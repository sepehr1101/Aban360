using Aban360.Api.Filters;
using Aban360.Common.ApplicationUser;
using Aban360.Common.Categories.ApiResponse;
using Aban360.MeterPool.Application.Features.Reading.Services;
using Aban360.MeterPool.Domain.Features.Reading.Dtos;
using Microsoft.AspNetCore.Mvc;

namespace Aban360.Api.Controllers.V1.MeterPool.Reading;

[Route("v1/traverse")]
public sealed class TraverseController(ITraverseService service) : BaseController
{
    [HttpGet("all")]
    [ProducesResponseType(typeof(ApiResponseEnvelope<IEnumerable<TraverseSummaryDto>>), StatusCodes.Status200OK)]
    public async Task<IActionResult> GetAll(CancellationToken cancellationToken)
    {
        return Ok(await service.GetAllAsync(cancellationToken));
    }

    [HttpGet("single/{id:int:min(1)}")]
    [ProducesResponseType(typeof(ApiResponseEnvelope<TraverseDetailDto>), StatusCodes.Status200OK)]
    public async Task<IActionResult> GetSingle(int id, CancellationToken cancellationToken)
    {
        TraverseDetailDto? result = await service.GetAsync(id, cancellationToken);
        return result is null ? NotFound() : Ok(result);
    }

    [HttpPost("create")]
    //[TypeFilter(typeof(EndpointAuthorizationFilter))]
    [ProducesResponseType(typeof(ApiResponseEnvelope<int>), StatusCodes.Status200OK)]
    public async Task<IActionResult> Create([FromBody] TraverseSaveDto input, CancellationToken cancellationToken)
    {
        IAppUser user = CurrentUser;
        IReadOnlyList<TraverseZoneDto>? zones = await service.ResolveZonesAsync(input.ZoneIds);
        if (zones is null)
        {
            return ClientError("یک یا چند شناسهٔ ناحیه نامعتبر است.");
        }

        return Ok(await service.CreateAsync(input, zones, user, cancellationToken));
    }

    [HttpPut("update/{id:int:min(1)}")]
   // [TypeFilter(typeof(EndpointAuthorizationFilter))]
    [ProducesResponseType(typeof(ApiResponseEnvelope<int>), StatusCodes.Status200OK)]
    public async Task<IActionResult> Update(int id, [FromBody] TraverseSaveDto input, CancellationToken cancellationToken)
    {
        IAppUser user = CurrentUser;
        IReadOnlyList<TraverseZoneDto>? zones = await service.ResolveZonesAsync(input.ZoneIds);
        if (zones is null)
        {
            return ClientError("یک یا چند شناسهٔ ناحیه نامعتبر است.");
        }

        return await service.UpdateAsync(id, input, zones, user, cancellationToken) ? Ok(id) : NotFound();
    }

    [HttpDelete("delete/{id:int:min(1)}")]
    //[TypeFilter(typeof(EndpointAuthorizationFilter))]
    [ProducesResponseType(typeof(ApiResponseEnvelope<int>), StatusCodes.Status200OK)]
    public async Task<IActionResult> Delete(int id, CancellationToken cancellationToken)
    {
        return await service.DeleteAsync(id, CurrentUser, cancellationToken) ? Ok(id) : NotFound();
    }
}
