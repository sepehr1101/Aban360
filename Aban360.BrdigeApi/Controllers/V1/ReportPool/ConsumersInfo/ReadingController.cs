using Aban360.Common.BaseEntities;
using Aban360.Common.Categories.ApiResponse;
using Aban360.Common.Extensions;
using Aban360.ReportPool.Application.Features.BuiltsIns.WaterTransactions.Handlers.Contracts;
using Aban360.ReportPool.Domain.Features.BuiltIns.WaterTransactions.Outputs;
using Microsoft.AspNetCore.Mvc;
using Aban360.ReportPool.Application.Features.ConsumersInfo.Queries.Contracts;
using Aban360.ReportPool.Domain.Features.ConsumersInfo.Dto;
using Aban360.BrdigeApi.Controllers.V1.ReportPool.ConsumersInfo;

namespace Aban360.BrdigeApi.Controllers.V1.ReportPool.ConsumersInfo
{
    public class ReadingController : BaseController
    {
        private readonly ILatestReadingBillHandler _latestReadingBillHandler;
        private readonly IReadingInBetweenHandler _readingInBetweenHandler;
        public ReadingController(ILatestReadingBillHandler latestReadingBillHandler, IReadingInBetweenHandler readingInBetweenHandler)
        {
            _latestReadingBillHandler = latestReadingBillHandler;
            _latestReadingBillHandler.NotNull(nameof(latestReadingBillHandler));
            _readingInBetweenHandler = readingInBetweenHandler;
            _readingInBetweenHandler.NotNull(nameof(_readingInBetweenHandler));
        }

        [HttpPost]
        [Route("~/v1/reading/latest")]
        [ProducesResponseType(typeof(ApiResponseEnvelope<LatestReadingBillDataOutputDto>), StatusCodes.Status200OK)]
        [ActionName("GetRaw")]
        public async Task<IActionResult> GetRawFromLatestReadingBill0([FromBody] SearchInput input, CancellationToken cancellationToken)
        {
            LatestReadingBillDataOutputDto result = await _latestReadingBillHandler.Handle_WithPreviousDb(input.Input, cancellationToken);
            return Ok(result);
        }

        [HttpPost]
        [Route("~/v1/reading/in-between")]
        [ProducesResponseType(typeof(ApiResponseEnvelope<LatestReadingBillDataOutputDto>), StatusCodes.Status200OK)]
        [ActionName("GetRaw")]
        public async Task<IActionResult> GetRawFromReadingHelper1([FromBody] ReadingInBetweenInput input, CancellationToken cancellationToken)
        {
            IEnumerable<ReadingInBetweenOutput> result = await _readingInBetweenHandler.Handle(input, cancellationToken);
            return Ok(result);
        }
    }
}
