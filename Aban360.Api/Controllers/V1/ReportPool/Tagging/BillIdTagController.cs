using Aban360.Common.Categories.ApiResponse;
using Aban360.Common.Extensions;
using Aban360.ReportPool.Application.Features.Tagging.Handlers.Commands.Contracts;
using Aban360.ReportPool.Domain.Features.Tagging;
using Microsoft.AspNetCore.Mvc;
using Aban360.ReportPool.Application.Features.Tagging.Handlers.Queries.Contracts;
using Aban360.ReportPool.Domain.Features.Tagging.CustomerWarehouse.Application.DTOs;
using Aban360.Api.Filters;

namespace Aban360.Api.Controllers.V1.ReportPool.Tagging
{
    public class BillIdTagController : BaseController
    {
        private readonly ICreateBillIdTagHandler _createHandler;
        private readonly IBillIdTagInsertExcelFileHandler _insertExcelFileHandler;
        private readonly IDeleteBillIdTagHandler _deleteHandler;
        private readonly IBillIdTagRemoveByTagIdsHandler _billIdTagRemoveByTagIdsHandler;
        private readonly IGetBillIdTagHandler _getHandler;
        public BillIdTagController(ICreateBillIdTagHandler createHandler, IBillIdTagInsertExcelFileHandler insertExcelFileHandler, IDeleteBillIdTagHandler deleteHandler, IBillIdTagRemoveByTagIdsHandler billIdTagRemoveByTagIdsHandler, IGetBillIdTagHandler getHandler)
        {
            _createHandler = createHandler;
            _createHandler.NotNull(nameof(createHandler));
            _insertExcelFileHandler = insertExcelFileHandler;
            _insertExcelFileHandler.NotNull(nameof(insertExcelFileHandler));
            _deleteHandler = deleteHandler;
            _deleteHandler.NotNull(nameof(deleteHandler));
            _billIdTagRemoveByTagIdsHandler = billIdTagRemoveByTagIdsHandler;
            _billIdTagRemoveByTagIdsHandler.NotNull(nameof(billIdTagRemoveByTagIdsHandler));
            _getHandler = getHandler;
            _getHandler.NotNull(nameof(getHandler));
        }

        [Route("~/v1/bill-id-tag/create")]
        [HttpPost, HttpPut]
        [ProducesResponseType(typeof(ApiResponseEnvelope<CreateBillIdTagDto>), StatusCodes.Status200OK)]
        public async Task<IActionResult> Create([FromBody] CreateBillIdTagDto dto)
        {
            var id = await _createHandler.Handle(dto);
            return Ok(dto);
        }

        [Route("~/v1/bill-id-tag/create-file")]
        [HttpPost, HttpPut]
        [ProducesResponseType(typeof(ApiResponseEnvelope<CreateBillIdTagDto>), StatusCodes.Status200OK)]
        public async Task<IActionResult> CreateByFile([FromForm] BillIdTagInsertByExcelFileInputDto dto, CancellationToken cancellationToken)
        {
            await _insertExcelFileHandler.Handle(dto, CurrentUser, cancellationToken);
            return Ok(dto);
        }

        [HttpDelete, HttpPost]
        [Route("~/v1/bill-id-tag/delete/{id:long}")]
        [ProducesResponseType(typeof(ApiResponseEnvelope<long>), StatusCodes.Status200OK)]
        public async Task<IActionResult> Delete(long id)
        {
            var result = await _deleteHandler.Handle(id);
            if (!result)
                return NotFound();
            return Ok(new { Id = id });
        }

        [HttpDelete, HttpPost]
        [Route("~/v1/bill-id-tag/delete")]
        [ProducesResponseType(typeof(ApiResponseEnvelope<BillIdTagRemoveByTagIdsOutputDto>), StatusCodes.Status200OK)]
        public async Task<IActionResult> DeleteByTagIds([FromBody] BillIdTagRemoveByTagIdsInputDto inputDto, CancellationToken cancellationToken)
        {
            BillIdTagRemoveByTagIdsOutputDto result = await _billIdTagRemoveByTagIdsHandler.Handle(inputDto, CurrentUser, cancellationToken);
            return Ok(result);
        }

        [HttpGet]
        [Route("~/v1/bill-id-tag/get/{billId}")]
        [ProducesResponseType(typeof(ApiResponseEnvelope<IEnumerable<BillIdTagDto>>), StatusCodes.Status200OK)]
        public async Task<IActionResult> GetByBillId(string billId)
        {
            var tags = await _getHandler.Handle(billId);
            return Ok(tags);
        }
    }
}
