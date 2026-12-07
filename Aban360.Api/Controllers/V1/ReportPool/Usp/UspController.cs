using Aban360.Api.Cronjobs;
using Aban360.Common.BaseEntities;
using Aban360.Common.Categories.ApiResponse;
using Aban360.Common.Extensions;
using Aban360.ReportPool.Application.Features.Usp.Handlers.Contracts;
using Aban360.ReportPool.Domain.Base;
using Aban360.ReportPool.Domain.Features.Usp.Input;
using Aban360.ReportPool.Domain.Features.Usp.Output;
using Microsoft.AspNetCore.Mvc;
using Aban360.Api.Filters;

namespace Aban360.Api.Controllers.V1.ReportPool.Usp
{
    public class UspController : BaseController
    {
        private readonly IUspFinancial2Handler _uspFinancialHandler;
        private readonly IReportGenerator _financialReportGenerator;
        private readonly IUspPayment2Handler _uspPaymentHandler;
        private readonly IReportGenerator _paymentReportGenerator;
        public UspController(IUspFinancial2Handler uspFinancialHandler, IReportGenerator financialReportGenerator, IUspPayment2Handler uspPaymentHandler, IReportGenerator paymentReportGenerator)
        {
            _uspFinancialHandler = uspFinancialHandler;
            _uspFinancialHandler.NotNull(nameof(uspFinancialHandler));
            _financialReportGenerator = financialReportGenerator;
            _financialReportGenerator.NotNull(nameof(financialReportGenerator));
            _uspPaymentHandler = uspPaymentHandler;
            _uspPaymentHandler.NotNull(nameof(uspPaymentHandler));
            _paymentReportGenerator = paymentReportGenerator;
            _paymentReportGenerator.NotNull(nameof(paymentReportGenerator));
        }

        [HttpPost]
        [Route("~/v1/usp/financial2")]
        [ProducesResponseType(typeof(ApiResponseEnvelope<IEnumerable<UspFinancial2Output>>), StatusCodes.Status200OK)]
        [ActionName("Get")]
        public async Task<IActionResult> GetFromUspFinancial20([FromBody] UspFinancial2Input input, CancellationToken cancellationToken)
        {
            ReportOutput<UspFinancial2Header, UspFinancial2Output> output = await _uspFinancialHandler.Handle(input, cancellationToken);
            return Ok(output);
        }

        [HttpPost]
        [Route("~/v1/usp/financial2/excel/{connectionId}")]
        [ProducesResponseType(typeof(ApiResponseEnvelope<IEnumerable<UspFinancial2Output>>), StatusCodes.Status200OK)]
        [ActionName("GetExcel")]
        public async Task<IActionResult> GetExcelFromUspFinancial20(string connectionId, [FromBody] UspFinancial2Input input, CancellationToken cancellationToken)
        {
            await _financialReportGenerator.FireAndInform(input, cancellationToken, _uspFinancialHandler.Handle, CurrentUser, ReportLiterals.UspFinancial2, connectionId);
            return Ok(input);
        }

        [HttpPost]
        [Route("~/v1/usp/payment2/raw")]
        [ProducesResponseType(typeof(ApiResponseEnvelope<IEnumerable<UspPayment2Output>>), StatusCodes.Status200OK)]
        [ActionName("Get")]
        public async Task<IActionResult> GetFromUspPayment21([FromBody] UspPayment2Input input, CancellationToken cancellationToken)
        {
            ReportOutput<UspPayment2Header, UspPayment2Output> output = await _uspPaymentHandler.Handle(input, cancellationToken);
            return Ok(output);
        }

        [HttpPost]
        [Route("~/v1/usp/payment2/excel/{connectionId}")]
        [ProducesResponseType(typeof(ApiResponseEnvelope<IEnumerable<UspPayment2Output>>), StatusCodes.Status200OK)]
        [ActionName("GetExcel")]
        public async Task<IActionResult> GetExcelFromUspPayment21(string connectionId, [FromBody] UspPayment2Input input, CancellationToken cancellationToken)
        {
            await _paymentReportGenerator.FireAndInform(input, cancellationToken, _uspPaymentHandler.Handle, CurrentUser, ReportLiterals.UspFinancial2, connectionId);
            return Ok(input);
        }
    }
}
