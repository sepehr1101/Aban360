using Aban360.Common.Db.Services;
using Aban360.Common.Extensions;
using Aban360.LocationPool.Domain.Features.MainHierarchy.Dto.Commands;
using Aban360.LocationPool.Domain.Features.MainHierarchy.Dto.Queries;
using Aban360.LocationPool.Domain.Features.MainHierarchy.Entities;
using Aban360.LocationPool.Persistence.Features.MainHierarchy.Commands.Contracts;
using Aban360.LocationPool.Persistence.Features.MainHierarchy.Queries.Contracts;
using AutoMapper;

namespace Aban360.LocationPool.Application.Features.MainHierarchy.Services;

public interface IReadingBlockService
{
    Task<ReadingBlockGetDto> GetSingleAsync(short id, CancellationToken cancellationToken);
    Task<ICollection<ReadingBlockGetDto>> GetAllAsync(int readingBoundId, CancellationToken cancellationToken);
    Task UpdateAsync(ReadingBlockUpdateDto updateDto, CancellationToken cancellationToken);
    Task DeleteAsync(ReadingBlockDeleteDto deleteDto, CancellationToken cancellationToken);
    Task CreateAsync(ReadingBlockCreateDto createDto, CancellationToken cancellationToken);
}

internal sealed class ReadingBlockService : IReadingBlockService
{
    private readonly IMapper _mapper;
    private readonly IReadingBlockQueryService _queries;
    private readonly IReadingBoundQueryService _boundQueries;
    private readonly IReadingBlockCommandService _commands;
    private readonly ICommonMemberQueryService _commonMemberQueryService;

    public ReadingBlockService(IMapper mapper, IReadingBlockQueryService queries, IReadingBlockCommandService commands, IReadingBoundQueryService boundQueries, ICommonMemberQueryService commonMemberQueryService)
    {
        mapper.NotNull(nameof(mapper));
        _mapper = mapper;
        queries.NotNull(nameof(queries));
        _queries = queries;
        commands.NotNull(nameof(commands));
        _commands = commands;
        boundQueries.NotNull(nameof(boundQueries));
        _boundQueries = boundQueries;
        _commonMemberQueryService = commonMemberQueryService;
        _commonMemberQueryService.NotNull(nameof(commonMemberQueryService));
    }

    public async Task<ReadingBlockGetDto> GetSingleAsync(short id, CancellationToken cancellationToken)
    {
        ReadingBlock readingBound = await _queries.Get(id);
        return _mapper.Map<ReadingBlockGetDto>(readingBound);
    }

    public async Task<ICollection<ReadingBlockGetDto>> GetAllAsync(int readingBoundId, CancellationToken cancellationToken)
    {
        ICollection<ReadingBlock> readingBlocks = await _queries.GetByBoundId(readingBoundId);
        return _mapper.Map<ICollection<ReadingBlockGetDto>>(readingBlocks);
    }

    public async Task UpdateAsync(ReadingBlockUpdateDto updateDto, CancellationToken cancellationToken)
    {
        ReadingBlock readingBlock = await _queries.Get(updateDto.Id);
        ReadingBound previousBound = readingBlock.ReadingBound;
        ReadingBound destinationBound = readingBlock.ReadingBoundId == updateDto.ReadingBoundId
            ? previousBound
            : await _boundQueries.Get(updateDto.ReadingBoundId);
        _mapper.Map(updateDto, readingBlock);
        previousBound.IsValid = false;
        destinationBound.IsValid = false;
        readingBlock.CustomerCount = await _commonMemberQueryService.GetCountByFromToReadingNumber(previousBound.ZoneId, readingBlock.FromReadingNumber, readingBlock.ToReadingNumber);
    }

    public async Task DeleteAsync(ReadingBlockDeleteDto deleteDto, CancellationToken cancellationToken)
    {
        ReadingBlock readingBlock = await _queries.Get(deleteDto.Id);
        ReadingBound bound = readingBlock.ReadingBound;
        await _commands.Remove(readingBlock);
        bound.IsValid = false;
    }

    public async Task CreateAsync(ReadingBlockCreateDto createDto, CancellationToken cancellationToken)
    {
        ReadingBlock readingBlock = _mapper.Map<ReadingBlock>(createDto);
        ReadingBound bound = await _boundQueries.Get(readingBlock.ReadingBoundId);
        await _commands.Add(readingBlock);
        bound.IsValid = false;
        readingBlock.CustomerCount = await _commonMemberQueryService.GetCountByFromToReadingNumber(bound.ZoneId, readingBlock.FromReadingNumber, readingBlock.ToReadingNumber);
    }
}
