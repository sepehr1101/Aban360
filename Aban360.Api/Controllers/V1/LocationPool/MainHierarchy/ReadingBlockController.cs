using Aban360.LocationPool.Application.Features.MainHierarchy.Services;
using Aban360.Common.Categories.ApiResponse;
using Aban360.Common.Extensions;
using Aban360.LocationPool.Domain.Features.MainHierarchy.Dto.Commands;
using Aban360.LocationPool.Domain.Features.MainHierarchy.Dto.Queries;
using Aban360.LocationPool.Persistence.Contexts.Contracts;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using System.Data;

namespace Aban360.Api.Controllers.V1.LocationPool.MainHierarchy
{
    [Route("v1/reading-block")]
    public class ReadingBlockController : BaseController
    {
        private readonly IUnitOfWork _uow;
        private readonly IReadingBlockService _service;

        public ReadingBlockController(IUnitOfWork uow, IReadingBlockService service)
        {
            uow.NotNull(nameof(uow));
            _uow = uow;
            service.NotNull(nameof(service));
            _service = service;
        }

        [HttpPost]
        [Route("create")]
        [ProducesResponseType(typeof(ApiResponseEnvelope<ReadingBlockCreateDto>), StatusCodes.Status200OK)]
        public async Task<IActionResult> Create([FromBody] ReadingBlockCreateDto createDto, CancellationToken cancellationToken)
        {
            await SaveBlockChange(() => _service.CreateAsync(createDto, cancellationToken), cancellationToken);

            return Ok(createDto);
        }

        [HttpPost, HttpPatch]
        [Route("update")]
        [ProducesResponseType(typeof(ApiResponseEnvelope<>), StatusCodes.Status200OK)]
        public async Task<IActionResult> Update([FromBody] ReadingBlockUpdateDto updateDto, CancellationToken cancellationToken)
        {
            await SaveBlockChange(() => _service.UpdateAsync(updateDto, cancellationToken), cancellationToken);

            return Ok(updateDto);
        }

        [HttpPost, HttpDelete]
        [Route("delete")]
        [ProducesResponseType(typeof(ApiResponseEnvelope<ReadingBlockDeleteDto>), StatusCodes.Status200OK)]
        public async Task<IActionResult> Delete([FromBody] ReadingBlockDeleteDto deleteDto, CancellationToken cancellationToken)
        {
            await SaveBlockChange(() => _service.DeleteAsync(deleteDto, cancellationToken), cancellationToken);

            return Ok(deleteDto);
        }

        private async Task SaveBlockChange(Func<Task> change, CancellationToken cancellationToken)
        {
            await using IDbContextTransaction transaction = await _uow.GetDatabase().BeginTransactionAsync(IsolationLevel.Serializable, cancellationToken);
            await change();
            await _uow.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
        }

        [HttpGet, HttpPost]
        [Route("single/{id}")]
        [ProducesResponseType(typeof(ApiResponseEnvelope<ICollection<ReadingBlockGetDto>>), StatusCodes.Status200OK)]
        public async Task<IActionResult> GetSingle(short id, CancellationToken cancellationToken)
        {
            ReadingBlockGetDto readingBlock = await _service.GetSingleAsync(id, cancellationToken);
            return Ok(readingBlock);
        }

        [HttpGet, HttpPost]
        [Route("all/{readingBoundId}")]
        [ProducesResponseType(typeof(ApiResponseEnvelope<ICollection<ReadingBlockGetDto>>), StatusCodes.Status200OK)]
        public async Task<IActionResult> GetAll(int readingBoundId,CancellationToken cancellationToken)
        {
            ICollection<ReadingBlockGetDto> readingBlocks = await _service.GetAllAsync(readingBoundId,cancellationToken);
            return Ok(readingBlocks);
        }
    }
}
