using Aban360.Common.Categories.ApiResponse;
using Aban360.Common.Extensions;
using Aban360.TaxPool.Application.Features.MaaherSTP.Handlers.Commands.Contracts;
using Aban360.TaxPool.Domain.Features.MaaherSTP.Dto.SendDto;
using Microsoft.AspNetCore.Mvc;
using Aban360.TaxPool.Application.Features.MaaherSTP.Handlers.Queries.Contracts;
using Aban360.TaxPool.Domain.Features.MaaherSTP.Dto.RecieveDto;
using Aban360.Api.Cronjobs;
using Aban360.Common.BaseEntities;
using Aban360.ReportPool.Domain.Base;
using Aban360.Api.Filters;
using IMaaherInvoiceQueriesService = global::Aban360.TaxPool.Application.Features.MaaherSTP.Services.IMaaherInvoiceQueriesService;

namespace Aban360.Api.Controllers.V1.TaxPool.MaaherTSP
{
    public class TaxController : BaseController
    {
        private readonly INewListCreateHandler _newListCreateHandler;
        private readonly ISentInvoiceHandler _sentInvoiceHandler;
        private readonly IMaaherInvoiceQueriesService _maaherInvoiceQueriesService;
        private readonly IReportGenerator _reportGenerator;
        public TaxController(INewListCreateHandler newListCreateHandler, ISentInvoiceHandler sentInvoiceHandler, IMaaherInvoiceQueriesService maaherInvoiceQueriesService, IReportGenerator reportGenerator)
        {
            _newListCreateHandler = newListCreateHandler;
            _newListCreateHandler.NotNull(nameof(newListCreateHandler));
            _sentInvoiceHandler = sentInvoiceHandler;
            _sentInvoiceHandler.NotNull(nameof(sentInvoiceHandler));
            _maaherInvoiceQueriesService = maaherInvoiceQueriesService;
            _maaherInvoiceQueriesService.NotNull(nameof(maaherInvoiceQueriesService));
            _reportGenerator = reportGenerator;
            _reportGenerator.NotNull(nameof(reportGenerator));
        }

        [HttpPost]
        [Route("~/v1/tax/create-list")]
        [ProducesResponseType(typeof(ApiResponseEnvelope<int>), StatusCodes.Status200OK)]
        public async Task<IActionResult> CreateList(NewListCreateDto inputDto, CancellationToken cancellationToken)
        {
            int newWrapperId = await _newListCreateHandler.Handle(inputDto, CurrentUser, cancellationToken);
            return Ok(newWrapperId);
        }

        [HttpPost]
        [Route("~/v1/tax/send-manual")]
        [ProducesResponseType(typeof(ApiResponseEnvelope<IEnumerable<MaaherResponseNew>>), StatusCodes.Status200OK)]
        public async Task<IActionResult> SendManual(ICollection<MaaherRequestWrapper_New> inputDto, CancellationToken cancellationToken)
        {
            IEnumerable<MaaherResponseNew> sentInvoiceRecieve = await _sentInvoiceHandler.Handle(inputDto, cancellationToken);
            return Ok(sentInvoiceRecieve);
        }

        [HttpPost]
        [Route("~/v1/tax/confirm/{id}")]
        [ProducesResponseType(typeof(ApiResponseEnvelope<IEnumerable<MaaherResponseNew>>), StatusCodes.Status200OK)]
        public async Task<IActionResult> Confirm(int id, CancellationToken cancellationToken)
        {
            IEnumerable<MaaherResponseNew> sentInvoiceRecieve = await _sentInvoiceHandler.Handle(id, CurrentUser, cancellationToken);
            return Ok(sentInvoiceRecieve);
        }

        [HttpPost]
        [Route("~/v1/tax/excel/{connectionId}")]
        public async Task<IActionResult> GetExcel(string connectionId, SearchByIdInput inputDto, CancellationToken cancellationToken)
        {
            await _reportGenerator.FireAndInform(inputDto, cancellationToken, _maaherInvoiceQueriesService.MaliatMaaherDetailGetByWrapperIdAsync, CurrentUser, ReportLiterals.ClientValidation, connectionId);
            return Ok(inputDto);
        }

        [HttpGet]
        [Route("~/v1/tax/all")]
        [ProducesResponseType(typeof(ApiResponseEnvelope<IEnumerable<MaliatMaaherWrapperGetDto>>), StatusCodes.Status200OK)]
        public async Task<IActionResult> All(CancellationToken cancellationToken)
        {
            IEnumerable<MaliatMaaherWrapperGetDto> result = await _maaherInvoiceQueriesService.MaliatMaaherWrapperGetAllAsync(cancellationToken);
            return Ok(result);
        }
    }
}
