using Aban360.ClaimPool.Application.Features.Request.Handler.Queries.Implementations;
using Aban360.ClaimPool.Application.Features.Request.Services;
using Aban360.ClaimPool.Domain.Features.Request.Dto.Commands;
using Aban360.ClaimPool.Domain.Features.Request.Dto.Queries;
using Aban360.Common.BaseEntities;
using Aban360.Common.Categories.ApiResponse;
using Aban360.Common.Extensions;
using Microsoft.AspNetCore.Mvc;

namespace Aban360.Api.Controllers.V1.ClaimPool.Request.Commands
{
    [Route("v1/request")]
    public class ConfirmController : BaseController
    {
        private readonly IRequestFinalizationService _confirmHandler;
        private readonly IRequestToRegisterHandler _toRegisterHandler;
        public ConfirmController(
            IRequestFinalizationService confirmHandler,
            IRequestToRegisterHandler toRegisterHandler)
        {
            _confirmHandler = confirmHandler;
            _confirmHandler.NotNull(nameof(confirmHandler));

            _toRegisterHandler = toRegisterHandler;
            _toRegisterHandler.NotNull(nameof(toRegisterHandler));
        }

        [HttpPost]
        [Route("confirm")]
        [ProducesResponseType(typeof(ApiResponseEnvelope<RequestConfirmInputDto>), StatusCodes.Status200OK)]
        public async Task<IActionResult> SetConfirm([FromBody] RequestConfirmInputDto inputDto, CancellationToken cancellationToken)
        {
            await _confirmHandler.RequestCofirmeAsync(inputDto, CurrentUser, cancellationToken);
            return Ok(inputDto);
        }

        [HttpPost, HttpGet]
        [Route("to-confirm/{zoneId}")]
        [ProducesResponseType(typeof(ApiResponseEnvelope<ReportOutput<RequestToRegisterHeaderGetDto, RequestToRegisterGetDto>>), StatusCodes.Status200OK)]
        public async Task<IActionResult> ToConfirm(int zoneId, CancellationToken cancellationToken)
        {
            ReportOutput<RequestToRegisterHeaderGetDto, RequestToRegisterGetDto> result = await _toRegisterHandler.Handle(zoneId, CurrentUser, cancellationToken);
            return Ok(result);
        }
    }
}
