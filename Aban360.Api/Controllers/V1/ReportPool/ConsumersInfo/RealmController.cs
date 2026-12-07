using Aban360.Common.BaseEntities;
using Aban360.Common.Categories.ApiResponse;
using Aban360.Common.Extensions;
using Aban360.ReportPool.Domain.Features.ConsumersInfo.Dto;
using Aban360.ReportPool.Persistence.Queries.Implementations;
using Microsoft.AspNetCore.Mvc;
using Aban360.Api.Filters;

namespace Aban360.Api.Controllers.V1.ReportPool.ConsumersInfo
{
    public class RealmController : BaseController
    {
        private readonly IEstateSummeryQueryService _estateSummeryQueryService;
        private readonly IFlatSummeryQueryService _flatSummeryQueryService;
        public RealmController(IEstateSummeryQueryService estateSummeryQueryService, IFlatSummeryQueryService flatSummeryQueryService)
        {
            _estateSummeryQueryService = estateSummeryQueryService;
            _estateSummeryQueryService.NotNull(nameof(estateSummeryQueryService));
            _flatSummeryQueryService = flatSummeryQueryService;
            _flatSummeryQueryService.NotNull(nameof(flatSummeryQueryService));
        }

        [HttpPost]
        [Route("~/v1/realm/estate")]
        [ProducesResponseType(typeof(ApiResponseEnvelope<IEnumerable<ResultEstateDto>>), StatusCodes.Status200OK)]
        [ActionName("Get")]
        public async Task<IActionResult> GetFromRealmEstateSummeryInfo([FromBody] SearchInput searchInput)
        {
            IEnumerable<ResultEstateDto> summary = await _estateSummeryQueryService.GetSummery(searchInput.Input);
            return Ok(summary);
        }

        [HttpPost]
        [Route("~/v1/realm/flat")]
        [ProducesResponseType(typeof(ApiResponseEnvelope<IEnumerable<ResultFlatDto>>), StatusCodes.Status200OK)]
        [ActionName("Get")]
        public async Task<IActionResult> GetFromRealmFlatSummeryInfo([FromBody] SearchInput searchInput)
        {
            IEnumerable<ResultFlatDto> summary = await _flatSummeryQueryService.GetInfo(searchInput.Input);
            return Ok(summary);
        }
    }
}
