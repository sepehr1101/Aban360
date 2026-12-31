using Aban360.ClaimPool.Application.Features.Request.Services;
using Aban360.Common.BaseEntities;
using Aban360.Common.Categories.ApiResponse;
using Microsoft.AspNetCore.Mvc;

namespace Aban360.Api.Controllers.V1.ClaimPool.Request.Queries;

[Route("v1/request/kartable")]
public sealed class RequestKartableDictionariesController(IRequestDictionariesService requestDictionaries) : BaseController
{
    [HttpGet("status-dictionary")]
    [ProducesResponseType(typeof(ApiResponseEnvelope<IEnumerable<NumericDictionary>>), StatusCodes.Status200OK)]
    public async Task<IActionResult> GetStatuses(CancellationToken cancellationToken)
    {
        IEnumerable<NumericDictionary> statuses = await requestDictionaries.KartableStatusesGetAsync(cancellationToken);
        return Ok(statuses);
    }

    [HttpGet("request-type-dictionary")]
    [ProducesResponseType(typeof(ApiResponseEnvelope<IEnumerable<NumericDictionary>>), StatusCodes.Status200OK)]
    public IActionResult GetRequestTypes()
    {
        IEnumerable<NumericDictionary> requestTypes = requestDictionaries.RequestTypesGet();
        return Ok(requestTypes);
    }
}
