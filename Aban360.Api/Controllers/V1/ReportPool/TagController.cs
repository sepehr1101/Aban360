using Aban360.Common.BaseEntities;
using Aban360.Common.Categories.ApiResponse;
using Aban360.Common.Extensions;
using Aban360.ReportPool.Application.Features.ConsumersInfo.Queries.Contracts;
using Aban360.ReportPool.Domain.Features.ConsumersInfo.Dto;
using Microsoft.AspNetCore.Mvc;
using Aban360.ReportPool.Application.Features.Tagging.Handlers.Commands.Contracts;
using Aban360.ReportPool.Domain.Features.Tagging.Commands;
using Microsoft.AspNetCore.Authorization;
using Aban360.ReportPool.Application.Features.Tagging.Handlers.Queries.Contracts;
using Aban360.ReportPool.Domain.Features.Tagging;
using Aban360.Api.Filters;

namespace Aban360.Api.Controllers.V1.ReportPool
{
    public class TagController : BaseController
    {
        private readonly ISpecialConditionTagsInfoGetHandler _specialConditionTagsInfoHandle;
        private readonly ICreateTagHandler _createHandler;
        private readonly IDeleteTagHandler _deleteHandler;
        private readonly IUpdateTagHandler _updateHandler;
        private readonly IGetTagHandler _getTagByIdHandler;
        private readonly IGetTagHandler _listTagsHandler;
        public TagController(ISpecialConditionTagsInfoGetHandler specialConditionTagsInfoHandle, ICreateTagHandler createHandler, IDeleteTagHandler deleteHandler, IUpdateTagHandler updateHandler, IGetTagHandler getTagByIdHandler, IGetTagHandler listTagsHandler)
        {
            _specialConditionTagsInfoHandle = specialConditionTagsInfoHandle;
            _specialConditionTagsInfoHandle.NotNull(nameof(specialConditionTagsInfoHandle));
            _createHandler = createHandler;
            _createHandler.NotNull(nameof(createHandler));
            _deleteHandler = deleteHandler;
            _deleteHandler.NotNull(nameof(deleteHandler));
            _updateHandler = updateHandler;
            _updateHandler.NotNull(nameof(updateHandler));
            _getTagByIdHandler = getTagByIdHandler;
            _getTagByIdHandler.NotNull(nameof(getTagByIdHandler));
            _listTagsHandler = listTagsHandler;
            _listTagsHandler.NotNull(nameof(listTagsHandler));
        }

        [HttpPost]
        [Route("~/v1/tag/info")]
        [ProducesResponseType(typeof(ApiResponseEnvelope<SpecialConditionTagsInfoDto>), StatusCodes.Status200OK)]
        public async Task<IActionResult> info(SearchInput searchInput, CancellationToken cancellationToken)
        {
            SpecialConditionTagsInfoDto summary = await _specialConditionTagsInfoHandle.Handle(searchInput.Input, cancellationToken);
            return Ok(summary);
        }

        [HttpPost]
        [ProducesResponseType(typeof(ApiResponseEnvelope<CreateTagDto>), StatusCodes.Status200OK)]
        [Route("~/v1/tag/create")]
        [AllowAnonymous]
        public async Task<IActionResult> Create([FromBody] CreateTagDto dto)
        {
            var id = await _createHandler.Handle(dto);
            return Ok(dto);
        }

        [HttpPost, HttpDelete]
        [ProducesResponseType(typeof(ApiResponseEnvelope<int>), StatusCodes.Status200OK)]
        [Route("~/v1/tag/delete/{id:int}")]
        public async Task<IActionResult> Delete(int id)
        {
            var result = await _deleteHandler.Handle(id);
            if (!result)
                return NotFound();
            return Ok(new { Id = id });
        }

        [HttpPut, HttpPost]
        [ProducesResponseType(typeof(ApiResponseEnvelope<UpdateTagDto>), StatusCodes.Status200OK)]
        [Route("~/v1/tag/update")]
        public async Task<IActionResult> Update([FromBody] UpdateTagDto dto)
        {
            var result = await _updateHandler.Handle(dto);
            if (!result)
                return NotFound();
            return Ok(dto);
        }

        [HttpGet]
        [ProducesResponseType(typeof(ApiResponseEnvelope<TagDto>), StatusCodes.Status200OK)]
        [Route("~/v1/tag/get/{id:int}")]
        public async Task<IActionResult> GetById(int id)
        {
            TagDto tag = await _getTagByIdHandler.Handle(id);
            if (tag == null)
                return NotFound();
            return Ok(tag);
        }

        [HttpGet]
        [Route("~/v1/tag/all")]
        [ProducesResponseType(typeof(ApiResponseEnvelope<IEnumerable<TagDto>>), StatusCodes.Status200OK)]
        public async Task<IActionResult> GetAll()
        {
            var tags = await _listTagsHandler.HandleAll();
            return Ok(tags);
        }
    }
}
