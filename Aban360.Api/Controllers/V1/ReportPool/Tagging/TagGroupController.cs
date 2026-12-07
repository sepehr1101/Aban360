using Aban360.Common.Categories.ApiResponse;
using Aban360.Common.Extensions;
using Aban360.ReportPool.Application.Features.Tagging.Handlers.Commands.Contracts;
using Aban360.ReportPool.Domain.Features.Tagging.Commands;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Aban360.ReportPool.Application.Features.Tagging.Handlers.Queries.Contracts;
using Aban360.ReportPool.Domain.Features.Tagging;
using Aban360.Common.BaseEntities;
using Aban360.Api.Filters;

namespace Aban360.Api.Controllers.V1.ReportPool.Tagging
{
    public class TagGroupController : BaseController
    {
        private readonly ICreateTagGroupHandler _createHandler;
        private readonly IDeleteTagGroupHandler _deleteHandler;
        private readonly IUpdateTagGroupHandler _updateHandler;
        private readonly IGetTagGroupHandler _getTagGroupByIdHandler;
        private readonly IGetTagGroupHandler _listTagGroupsHandler;
        public TagGroupController(ICreateTagGroupHandler createHandler, IDeleteTagGroupHandler deleteHandler, IUpdateTagGroupHandler updateHandler, IGetTagGroupHandler getTagGroupByIdHandler, IGetTagGroupHandler listTagGroupsHandler)
        {
            _createHandler = createHandler;
            _createHandler.NotNull(nameof(createHandler));
            _deleteHandler = deleteHandler;
            _deleteHandler.NotNull(nameof(deleteHandler));
            _updateHandler = updateHandler;
            _updateHandler.NotNull(nameof(updateHandler));
            _getTagGroupByIdHandler = getTagGroupByIdHandler;
            _getTagGroupByIdHandler.NotNull(nameof(getTagGroupByIdHandler));
            _listTagGroupsHandler = listTagGroupsHandler;
            _listTagGroupsHandler.NotNull(nameof(listTagGroupsHandler));
        }

        [HttpPost]
        [ProducesResponseType(typeof(ApiResponseEnvelope<CreateTagGroupDto>), StatusCodes.Status200OK)]
        [Route("~/v1/tag-group/create")]
        [AllowAnonymous]
        public async Task<IActionResult> Create([FromBody] CreateTagGroupDto dto)
        {
            var id = await _createHandler.Handle(dto);
            return Ok(dto);
        }

        [HttpDelete, HttpPost]
        [ProducesResponseType(typeof(ApiResponseEnvelope<int>), StatusCodes.Status200OK)]
        [Route("~/v1/tag-group/delete/{id:int}")]
        public async Task<IActionResult> Delete(int id)
        {
            var result = await _deleteHandler.Handle(id);
            if (!result)
                return NotFound();
            return Ok(new { Id = id });
        }

        [HttpPatch, HttpPost]
        [ProducesResponseType(typeof(ApiResponseEnvelope<UpdateTagGroupDto>), StatusCodes.Status200OK)]
        [Route("~/v1/tag-group/update")]
        public async Task<IActionResult> Update([FromBody] UpdateTagGroupDto dto)
        {
            var result = await _updateHandler.Handle(dto);
            if (!result)
                return NotFound();
            return Ok(dto);
        }

        [HttpGet]
        [ProducesResponseType(typeof(ApiResponseEnvelope<TagGroupDto>), StatusCodes.Status200OK)]
        [Route("~/v1/tag-group/by-id/{id:int}")]
        public async Task<IActionResult> GetById(int id)
        {
            TagGroupDto group = await _getTagGroupByIdHandler.Handle(id);
            if (group == null)
                return NotFound();
            return Ok(group);
        }

        [HttpGet]
        [Route("~/v1/tag-group/all")]
        [ProducesResponseType(typeof(ApiResponseEnvelope<IEnumerable<TagGroupDto>>), StatusCodes.Status200OK)]
        public async Task<IActionResult> GetAll()
        {
            IEnumerable<TagGroupDto> groups = await _listTagGroupsHandler.HandleAll();
            return Ok(groups);
        }

        [HttpGet]
        [Route("~/v1/tag-group/dictionary")]
        [ProducesResponseType(typeof(ApiResponseEnvelope<IEnumerable<NumericDictionary>>), StatusCodes.Status200OK)]
        public async Task<IActionResult> GetDictionary()
        {
            IEnumerable<TagGroupDto> groups = await _listTagGroupsHandler.HandleAll();
            IEnumerable<NumericDictionary> dictionary = groups.OrderBy(g => g.MainTagGroupTitle).OrderBy(g => g.Title).Select(g => new NumericDictionary(g.Id, $"{g.MainTagGroupTitle}-{g.Title}"));
            return Ok(dictionary);
        }
    }
}
