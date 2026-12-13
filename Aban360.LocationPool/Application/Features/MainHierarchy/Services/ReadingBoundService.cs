using Aban360.Common.Db.Services;
using Aban360.Common.Exceptions;
using Aban360.Common.Extensions;
using Aban360.Common.Literals;
using Aban360.LocationPool.Domain.Features.MainHierarchy.Dto.Commands;
using Aban360.LocationPool.Domain.Features.MainHierarchy.Dto.Queries;
using Aban360.LocationPool.Domain.Features.MainHierarchy.Entities;
using Aban360.LocationPool.Persistence.Features.MainHierarchy.Commands.Contracts;
using Aban360.LocationPool.Persistence.Features.MainHierarchy.Queries.Contracts;
using AutoMapper;
using System.Globalization;
using System.Numerics;

namespace Aban360.LocationPool.Application.Features.MainHierarchy.Services;

public interface IReadingBoundService
{
    Task<ReadingBoundGetDto> GetSingleAsync(short id, CancellationToken cancellationToken);
    Task<ICollection<ReadingBoundGetDto>> GetByZoneIdAsync(int zoneId, CancellationToken cancellationToken);
    Task<ICollection<ReadingBoundGetDto>> GetAllAsync(CancellationToken cancellationToken);
    Task UpdateAsync(ReadingBoundUpdateDto updateDto, CancellationToken cancellationToken);
    Task ValidateAsync(ReadingBoundIsValidUpdateDto updateDto, CancellationToken cancellationToken);
    Task DeleteAsync(ReadingBoundDeleteDto deleteDto, CancellationToken cancellationToken);
    Task CreateAsync(ReadingBoundCreateDto createDto, CancellationToken cancellationToken);
}

internal sealed class ReadingBoundService : IReadingBoundService
{
    private readonly IMapper _mapper;
    private readonly IReadingBoundQueryService _readingBoundQueryService;
    private readonly IReadingBlockQueryService _readingBlockQueryService;
    private readonly IReadingBoundCommandService _readingBoundCommandService;
    private readonly ICommonMemberQueryService _commonMemberQueryService;
    public ReadingBoundService(IMapper mapper, IReadingBoundQueryService readingBoundQueryService, IReadingBlockQueryService readingBlockQueryService, IReadingBoundCommandService readingBoundCommandService, ICommonMemberQueryService commonMemberQueryService)
    {
        mapper.NotNull(nameof(mapper));
        _mapper = mapper;
        readingBoundQueryService.NotNull(nameof(readingBoundQueryService));
        _readingBoundQueryService = readingBoundQueryService;
        readingBlockQueryService.NotNull(nameof(readingBlockQueryService));
        _readingBlockQueryService = readingBlockQueryService;
        readingBoundCommandService.NotNull(nameof(readingBoundCommandService));
        _readingBoundCommandService = readingBoundCommandService;
        _commonMemberQueryService = commonMemberQueryService;
        _commonMemberQueryService.NotNull(nameof(commonMemberQueryService));
    }

    public async Task<ReadingBoundGetDto> GetSingleAsync(short id, CancellationToken cancellationToken)
    {
        ReadingBound readingBound = await _readingBoundQueryService.Get(id);
        return _mapper.Map<ReadingBoundGetDto>(readingBound);
    }

    public async Task<ICollection<ReadingBoundGetDto>> GetByZoneIdAsync(int zoneId, CancellationToken cancellationToken)
    {
        ICollection<ReadingBound> readingBound = await _readingBoundQueryService.GetByZoneId(zoneId);
        return _mapper.Map<ICollection<ReadingBoundGetDto>>(readingBound);
    }

    public async Task<ICollection<ReadingBoundGetDto>> GetAllAsync(CancellationToken cancellationToken)
    {
        ICollection<ReadingBound> readingBound = await _readingBoundQueryService.Get();
        return _mapper.Map<ICollection<ReadingBoundGetDto>>(readingBound);
    }

    public async Task UpdateAsync(ReadingBoundUpdateDto updateDto, CancellationToken cancellationToken)
    {
        ReadingBound readingBound = await _readingBoundQueryService.Get(updateDto.Id);
        _mapper.Map(updateDto, readingBound);
        readingBound.IsValid = false;
        readingBound.CustomerCount = await _commonMemberQueryService.GetCountByFromToReadingNumber(readingBound.ZoneId, readingBound.FromReadingNumber, readingBound.ToReadingNumber);
    }

    public async Task ValidateAsync(ReadingBoundIsValidUpdateDto updateDto, CancellationToken cancellationToken)
    {
        ReadingBound readingBound = await _readingBoundQueryService.Get(updateDto.Id);
        readingBound.IsValid = false;

        ICollection<ReadingBlock> readingBlocks = await _readingBlockQueryService.GetByBoundId(readingBound.Id);
        if (readingBlocks.Count == 0 || readingBlocks.Any(block =>
            string.IsNullOrWhiteSpace(block.FromReadingNumber) || string.IsNullOrWhiteSpace(block.ToReadingNumber)))
        {
            throw new ReadingException(ExceptionLiterals.ReadingBlockNotFound);
        }
        if (readingBound.CustomerCount == 0 || readingBlocks.Any(b => b.CustomerCount == 0))
        {
            throw new ReadingException(ExceptionLiterals.InvalidZeroCustomer);
        }
        BigInteger boundStart = ParseReadingNumber(readingBound.FromReadingNumber);
        BigInteger boundEnd = ParseReadingNumber(readingBound.ToReadingNumber);
        if (readingBound.FromReadingNumber.Length != readingBound.ToReadingNumber.Length || boundStart > boundEnd)
        {
            throw new ReadingException(ExceptionLiterals.InvalidBlocksReadingNumber);
        }

        int readingNumberLength = readingBound.FromReadingNumber.Length;
        BigInteger expectedStart = boundStart;
        bool firstBlock = true;
        foreach (ReadingBlock block in readingBlocks.OrderBy(block => block.FromReadingNumber, StringComparer.Ordinal))
        {
            if (block.FromReadingNumber.Length != readingNumberLength || block.ToReadingNumber.Length != readingNumberLength)
            {
                throw new ReadingException(ExceptionLiterals.InvalidBlocksReadingNumberChars);
            }

            BigInteger blockStart = ParseReadingNumber(block.FromReadingNumber);
            BigInteger blockEnd = ParseReadingNumber(block.ToReadingNumber);
            if (blockStart > blockEnd)
            {
                throw new ReadingException(ExceptionLiterals.InvalidBlocksReadingNumber);
            }
            if (blockStart != expectedStart)
            {
                throw new ReadingException(firstBlock
                    ? ExceptionLiterals.InvalidBoundAndBlockStartReadingNumber
                    : string.Format(ExceptionLiterals.InvalidStartReadingNumber, block.Title));
            }

            expectedStart = blockEnd + 1;
            firstBlock = false;
        }

        if (expectedStart != boundEnd + 1)
        {
            throw new ReadingException(ExceptionLiterals.InvalidBoundAndBlockEndReadingNumber);
        }
        readingBound.IsValid = true;
    }

    private static BigInteger ParseReadingNumber(string readingNumber)
    {
        if (string.IsNullOrEmpty(readingNumber) || !readingNumber.All(char.IsAsciiDigit))
        {
            throw new ReadingException(ExceptionLiterals.InvalidBlocksReadingNumber);
        }
        return BigInteger.Parse(readingNumber, NumberStyles.None, CultureInfo.InvariantCulture);
    }

    public async Task DeleteAsync(ReadingBoundDeleteDto deleteDto, CancellationToken cancellationToken)
    {
        ReadingBound readingBound = await _readingBoundQueryService.Get(deleteDto.Id);
        await _readingBoundCommandService.Remove(readingBound);
    }

    public async Task CreateAsync(ReadingBoundCreateDto createDto, CancellationToken cancellationToken)
    {
        ReadingBound readingBound = _mapper.Map<ReadingBound>(createDto);
        readingBound.IsValid = false;
        readingBound.CustomerCount = await _commonMemberQueryService.GetCountByFromToReadingNumber(readingBound.ZoneId, readingBound.FromReadingNumber, readingBound.ToReadingNumber);
        await _readingBoundCommandService.Add(readingBound);
    }

}
