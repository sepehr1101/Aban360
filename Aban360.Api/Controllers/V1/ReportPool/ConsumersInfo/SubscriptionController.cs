using Aban360.Common.BaseEntities;
using Aban360.Common.Categories.ApiResponse;
using Aban360.Common.Extensions;
using Aban360.ReportPool.Application.Features.Transactions.Handler.Contracts;
using Aban360.ReportPool.Domain.Features.Transactions;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Aban360.ReportPool.Application.Features.ConsumersInfo.Queries.Contracts;
using Aban360.ReportPool.Domain.Features.ConsumersInfo.Dto;
using Aban360.UserPool.Domain.Constants;

namespace Aban360.Api.Controllers.V1.ReportPool.ConsumersInfo
{
    [Route("v1/subscription")]
    public class SubscriptionController : BaseController
    {
        private readonly ISubscriptionEventHandler _subscriptionEventHandler;
        private readonly ISubscriptionSummaryInfoGetHandler _subscriptionSummaryInfoGetHandler;
        public SubscriptionController(ISubscriptionEventHandler subscriptionEventHandler, ISubscriptionSummaryInfoGetHandler subscriptionSummaryInfoGetHandler)
        {
            _subscriptionEventHandler = subscriptionEventHandler;
            _subscriptionEventHandler.NotNull(nameof(subscriptionEventHandler));
            _subscriptionSummaryInfoGetHandler = subscriptionSummaryInfoGetHandler;
            _subscriptionSummaryInfoGetHandler.NotNull(nameof(subscriptionSummaryInfoGetHandler));
        }

        [HttpPost]
        [Route("events-summary")]
        [ProducesResponseType(typeof(ApiResponseEnvelope<ReportOutput<WaterEventsSummaryOutputHeaderDto, WaterEventsSummaryOutputDataDto>>), StatusCodes.Status200OK)]
        public async Task<IActionResult> GetEventsSummaryInfo([FromBody] SubscriptionCardexInput searchInput, CancellationToken cancellationToken)
        {
            ReportOutput<WaterEventsSummaryOutputHeaderDto, WaterEventsSummaryOutputDataDto> items = await _subscriptionEventHandler.Handle(searchInput, cancellationToken);
            return Ok(items);
        }

        [HttpPost]
        [Route("sti")]
        [ProducesResponseType(typeof(ApiResponseEnvelope<JsonReportId>), StatusCodes.Status200OK)]
        [AllowAnonymous]
        public async Task<IActionResult> GetStiReport([FromBody] SubscriptionCardexInput searchInput, CancellationToken cancellationToken)
        {
            int reportCode = 230;
            ReportOutput<WaterEventsSummaryOutputHeaderDto, WaterEventsSummaryOutputDataDto> calculationDetails = await _subscriptionEventHandler.Handle(searchInput, cancellationToken);
            JsonReportId reportId = await JsonOperation.ExportToJson(calculationDetails, cancellationToken, reportCode, true);
            return Ok(reportId);
        }

        [HttpPost]
        [Route("reconcile-debt")]
        [ProducesResponseType(typeof(ApiResponseEnvelope<long>), StatusCodes.Status200OK)]
        public async Task<IActionResult> ReconcileDebt([FromBody] SearchInput input, CancellationToken cancellationToken)
        {
            long debt = await _subscriptionEventHandler.ReconcileDebtAsync(input.Input, CurrentUser, cancellationToken);
            return Ok(debt);
        }

        //with-last-db
        [HttpPost]
        [Route("events-summary-lastdb")]
        [ProducesResponseType(typeof(ApiResponseEnvelope<ReportOutput<WaterEventsSummaryOutputHeaderDto, WaterEventsSummaryOutputDataDto>>), StatusCodes.Status200OK)]
        //[Authorize(Roles = BaseRoles.Admin)]
        public async Task<IActionResult> GetEventsSummaryInfo_LastDb([FromBody] SubscriptionCardexInput searchInput, CancellationToken cancellationToken)
        {
            ReportOutput<WaterEventsSummaryOutputHeaderDto, WaterEventsSummaryOutputDataDto> items = await _subscriptionEventHandler.HandleWithLastDb(searchInput, cancellationToken);
            return Ok(items);
        }

        [HttpPost]
        [Route("sti-lastdb")]
        [ProducesResponseType(typeof(ApiResponseEnvelope<JsonReportId>), StatusCodes.Status200OK)]
        public async Task<IActionResult> GetStiReport_LastDb([FromBody] SubscriptionCardexInput searchInput, CancellationToken cancellationToken)
        {
            int reportCode = 230;
            ReportOutput<WaterEventsSummaryOutputHeaderDto, WaterEventsSummaryOutputDataDto> calculationDetails = await _subscriptionEventHandler.HandleWithLastDb(searchInput, cancellationToken);
            JsonReportId reportId = await JsonOperation.ExportToJson(calculationDetails, cancellationToken, reportCode);
            return Ok(reportId);
        }

        [HttpPost]
        [Route("summary")]
        [ProducesResponseType(typeof(ApiResponseEnvelope<ConsumerSummaryDto>), StatusCodes.Status200OK)]
        public async Task<IActionResult> GetSummaryInfo([FromBody] SearchInput searchInput, CancellationToken cancellation)
        {
            ConsumerSummaryDto summary = await _subscriptionSummaryInfoGetHandler.Handle(searchInput.Input, cancellation);
            return Ok(summary);
        }

        [HttpGet]
        [Route("summary/{billId}")]
        [ProducesResponseType(typeof(ApiResponseEnvelope<ConsumerSummaryDto>), StatusCodes.Status200OK)]
        public async Task<IActionResult> GetSummaryInfoByQuery(string billId, CancellationToken cancellation)
        {
            ConsumerSummaryDto summary = await _subscriptionSummaryInfoGetHandler.Handle(billId, cancellation);
            return Ok(summary);
        }
    }
}
