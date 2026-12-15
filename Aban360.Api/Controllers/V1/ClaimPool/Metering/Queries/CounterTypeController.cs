using Aban360.ClaimPool.Application.Features.Metering.Services;
using Aban360.ClaimPool.Domain.Features.Metering.Dto.Queries;
using Aban360.Common.BaseEntities;
using Aban360.Common.Categories.ApiResponse;
using Aban360.Common.Extensions;
using Microsoft.AspNetCore.Mvc;

namespace Aban360.Api.Controllers.V1.ClaimPool.Metering.Queries
{
    [Route("v1/counter-type")]
    public class CounterTypeController : BaseController
    {
        private readonly ICounterTypeService _service;
        public CounterTypeController(ICounterTypeService service)
        {
            _service = service;
            service.NotNull(nameof(service));
        }
        [HttpGet, HttpPost]
        [Route("single/{id}")]
        [ProducesResponseType(typeof(ApiResponseEnvelope<NumericDictionary>), StatusCodes.Status200OK)]
        public async Task<IActionResult> GetAll(short id, CancellationToken cancellationToken)
        {
            NumericDictionary CounterType = await _service.GetSingleAsync(id, cancellationToken);
            return Ok(CounterType);
        }

        [HttpGet, HttpPost]
        [Route("all")]
        [ProducesResponseType(typeof(ApiResponseEnvelope<IEnumerable<NumericDictionary>>), StatusCodes.Status200OK)]
        public async Task<IActionResult> GetAll(CancellationToken cancellationToken)
        {
            IEnumerable<NumericDictionary> CounterTypes = await _service.GetAllAsync(cancellationToken);
            return Ok(CounterTypes);
        }
    }

}
