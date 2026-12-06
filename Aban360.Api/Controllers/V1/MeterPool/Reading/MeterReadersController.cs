using Aban360.Common.Categories.ApiResponse;
using Aban360.ReportPool.Domain.Base;
using Aban360.UserPool.Application.Features.Auth.Services;
using Aban360.UserPool.Domain.Features.Auth.Dto.Queries;
using Microsoft.AspNetCore.Mvc;

namespace Aban360.Api.Controllers.V1.MeterPool.Reading;

[Route("v1/meter-reading")]
public sealed class MeterReadersController(IUserSearchService userSearchService) : BaseController
{
    [HttpGet("readers/{zoneId:int:min(1)}")]
    [ProducesResponseType(typeof(ApiResponseEnvelope<IEnumerable<UserQueryDto>>), StatusCodes.Status200OK)]
    public async Task<IActionResult> GetReadersByZone(int zoneId, CancellationToken cancellationToken)
    {
        IEnumerable<UserQueryDto> readers = await userSearchService.SearchByRoleAndZoneAsync(
            ReportLiterals.ReaderRoleId, zoneId, cancellationToken);

        return Ok(readers);
    }
}
