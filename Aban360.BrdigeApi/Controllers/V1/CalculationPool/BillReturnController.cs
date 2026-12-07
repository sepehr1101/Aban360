using Aban360.Common.BaseEntities;
using Aban360.Common.Categories.ApiResponse;
using Aban360.Common.Extensions;
using Aban360.OldCalcPool.Application.Features.WaterReturn.Handlers.Commands.Contracts;
using Aban360.OldCalcPool.Domain.Features.WaterReturn.Dto.Queries;
using Microsoft.AspNetCore.Mvc;
using Aban360.OldCalcPool.Domain.Features.Processing.Dto.Queries.Output;
using Aban360.BrdigeApi.Controllers.V1.CalculationPool;

namespace Aban360.BrdigeApi.Controllers.V1.CalculationPool
{
    public class BillReturnController : BaseController
    {
        private readonly IReturnBillSetConfirmHandler _returnConfirmHandler;
        private readonly IReturnBillPartialHandler _billToReturnedHandler;
        private readonly IReturnBillFullHandler _billFullHandler;
        public BillReturnController(IReturnBillSetConfirmHandler returnConfirmHandler, IReturnBillPartialHandler billToReturnedHandler, IReturnBillFullHandler billFullHandler)
        {
            _returnConfirmHandler = returnConfirmHandler;
            _returnConfirmHandler.NotNull(nameof(returnConfirmHandler));
            _billToReturnedHandler = billToReturnedHandler;
            _billToReturnedHandler.NotNull(nameof(billToReturnedHandler));
            _billFullHandler = billFullHandler;
            _billFullHandler.NotNull(nameof(billFullHandler));
        }

        [HttpPost]
        [Route("~/v1/bill-return/confirm")]
        [ProducesResponseType(typeof(ApiResponseEnvelope<FlatReportOutput<ReturnBillHeaderOutputDto, ReturnBillOutputDto>>), StatusCodes.Status200OK)]
        public async Task<IActionResult> Confirm([FromBody] ReturnBillSetConfirmInputDto input, CancellationToken cancellationToken)
        {
            FlatReportOutput<ReturnBillHeaderOutputDto, ReturnBillOutputDto> result = await _returnConfirmHandler.Handle(input, CurrentUser, cancellationToken);
            return Ok(result);
        }

        [HttpPost]
        [Route("~/v1/bill-return/partial")]
        [ProducesResponseType(typeof(ApiResponseEnvelope<FlatReportOutput<ReturnBillHeaderOutputDto, ReturnBillOutputDto>>), StatusCodes.Status200OK)]
        public async Task<IActionResult> PartialReturn([FromBody] ReturnBillPartialInputDto input, CancellationToken cancellationToken)
        {
            FlatReportOutput<ReturnBillHeaderOutputDto, ReturnBillOutputDto> result = await _billToReturnedHandler.Handle(input, CurrentUser, cancellationToken);
            return Ok(result);
        }

        [HttpPost]
        [Route("~/v1/bill-return/full")]
        [ProducesResponseType(typeof(ApiResponseEnvelope<FlatReportOutput<ReturnBillHeaderOutputDto, ReturnBillOutputDto>>), StatusCodes.Status200OK)]
        public async Task<IActionResult> FullReturn([FromBody] ReturnBillFullInputDto input, CancellationToken cancellationToken)
        {
            FlatReportOutput<ReturnBillHeaderOutputDto, ReturnBillOutputDto> result = await _billFullHandler.Handle(input, CurrentUser, cancellationToken);
            return Ok(result);
        }
    }
}
