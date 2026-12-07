using Aban360.Common.BaseEntities;
using Aban360.Common.Categories.ApiResponse;
using Aban360.Common.Extensions;
using Aban360.ReportPool.Application.Features.BuiltsIns.CustomersTransactions.Handlers.Contracts;
using Aban360.ReportPool.Domain.Features.BuiltIns.CustomersTransactions.Outputs;
using Microsoft.AspNetCore.Mvc;
using Aban360.BrdigeApi.Controllers.V1;
using Aban360.ReportPool.Application.Features.ConsumersInfo.Queries.Contracts;
using Aban360.ReportPool.Domain.Features.ConsumersInfo.Dto;
using Aban360.ReportPool.Domain.Features.Transactions;
using Aban360.ReportPool.Persistence.Features.Transactions.Contracts;
using Microsoft.AspNetCore.Authorization;
using Aban360.ReportPool.Domain.Features.BuiltIns.CustomersTransactions.Inputs;
using Aban360.BrdigeApi.Controllers.V1.ReportPool.ConsumersInfo;

namespace Aban360.BrdigeApi.Controllers.V1.ReportPool.ConsumersInfo
{
    public class CustomerController : BaseController
    {
        private readonly ICustomerInfoHandler _customerInfoByBillIdHandler;
        private readonly ICustomerInfoWithSameMobileNumberHandler _customerInfoWithSameMobileNumber;
        private readonly IConsumerSummaryGetHandler _consumerSummaryGetHandler;
        private readonly ILatestDebtService _latestDebtService;
        private readonly ICustomerValidateByBillIdHandler _customerValidateByBillIdHandler;
        private readonly ICustomerOldInfoHandler _customerOldInfoHandler;
        public CustomerController(ICustomerInfoHandler customerInfoByBillIdHandler, ICustomerInfoWithSameMobileNumberHandler customerInfoWithSameMobileNumber, IConsumerSummaryGetHandler consumerSummaryGetHandler, ILatestDebtService latestDebtService, ICustomerValidateByBillIdHandler customerValidateByBillIdHandler, ICustomerOldInfoHandler customerOldInfoHandler)
        {
            _customerInfoByBillIdHandler = customerInfoByBillIdHandler;
            _customerInfoByBillIdHandler.NotNull(nameof(customerInfoByBillIdHandler));
            _customerInfoWithSameMobileNumber = customerInfoWithSameMobileNumber;
            _customerInfoWithSameMobileNumber.NotNull(nameof(_customerInfoWithSameMobileNumber));
            _consumerSummaryGetHandler = consumerSummaryGetHandler;
            _consumerSummaryGetHandler.NotNull(nameof(_consumerSummaryGetHandler));
            _latestDebtService = latestDebtService;
            _latestDebtService.NotNull(nameof(_latestDebtService));
            _customerValidateByBillIdHandler = customerValidateByBillIdHandler;
            _customerValidateByBillIdHandler.NotNull(nameof(customerValidateByBillIdHandler));
            _customerOldInfoHandler = customerOldInfoHandler;
            _customerOldInfoHandler.NotNull(nameof(customerOldInfoHandler));
        }

        [HttpPost]
        [Route("~/v1/customer/info")]
        [ProducesResponseType(typeof(ApiResponseEnvelope<CustomerInfoByBillIdOutputDto>), StatusCodes.Status200OK)]
        [ActionName("GetByBillId")]
        public async Task<IActionResult> GetByBillIdFromCustomerInfoByBillId0(SearchInput input, CancellationToken cancellationToken)
        {
            CustomerInfoByBillIdOutputDto customerInfo = await _customerInfoByBillIdHandler.Handle(input, cancellationToken);
            return Ok(customerInfo);
        }

        [HttpPost]
        [Route("~/v1/customer/by-mobile")]
        [ProducesResponseType(typeof(ApiResponseEnvelope<ReportOutput<CustomerInfoWithSameMobileNumberHeaderOutputDto, CustomerInfoWithSameMobileNumberDataOutputDto>>), StatusCodes.Status200OK)]
        public async Task<IActionResult> GetRaw([FromBody] SearchInput input, CancellationToken cancellationToken)
        {
            ReportOutput<CustomerInfoWithSameMobileNumberHeaderOutputDto, CustomerInfoWithSameMobileNumberDataOutputDto> customerInfo = await _customerInfoWithSameMobileNumber.Handle(input.Input, cancellationToken);
            return Ok(customerInfo);
        }

        [HttpPost]
        [Route("~/v1/customer/summary")]
        [ProducesResponseType(typeof(ApiResponseEnvelope<ConsumerSummaryDto>), StatusCodes.Status200OK)]
        public async Task<IActionResult> GetSummaryInfo([FromBody] SearchInput searchInput, CancellationToken cancellationToken)
        {
            ConsumerSummaryDto summary = await _consumerSummaryGetHandler.Handle(searchInput.Input, cancellationToken);
            return Ok(summary);
        }

        [AllowAnonymous]
        [HttpPost]
        [Route("~/v1/customer/latest-debt")]
        [ProducesResponseType(typeof(ApiResponseEnvelope<LatestDebtDto>), StatusCodes.Status200OK)]
        public async Task<IActionResult> GetLatestDebt([FromBody] SearchInput searchInput)
        {
            LatestDebtDto latestDebtDto = await _latestDebtService.GetLatestDebt(searchInput.Input);
            return Ok(latestDebtDto);
        }

        [HttpPost]
        [Route("~/v1/customer/validate")]
        [ProducesResponseType(typeof(ApiResponseEnvelope<CustomerBillIdValidateDto>), StatusCodes.Status200OK)]
        public async Task<IActionResult> Validate(SearchInput input, CancellationToken cancellationToken)
        {
            CustomerBillIdValidateDto customerInfo = await _customerValidateByBillIdHandler.Handle(input, CurrentUser, cancellationToken);
            return Ok(customerInfo);
        }

        [HttpPost]
        [Route("~/v1/customer/old-info")]
        [ProducesResponseType(typeof(ApiResponseEnvelope<CustomerOldInfoOutputDto>), StatusCodes.Status200OK)]
        [ActionName("GetByBillId")]
        public async Task<IActionResult> GetByBillIdFromGetCustomerOldInfo4(CustomerOldInfoInputDto input, CancellationToken cancellationToken)
        {
            CustomerOldInfoOutputDto customerInfo = await _customerOldInfoHandler.Handle(input, cancellationToken);
            return Ok(customerInfo);
        }
    }
}
