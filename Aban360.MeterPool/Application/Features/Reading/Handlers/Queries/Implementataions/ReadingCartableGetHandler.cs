using Aban360.Common.ApplicationUser;
using Aban360.Common.BaseEntities;
using Aban360.Common.Db.Services;
using Aban360.Common.Extensions;
using Aban360.LocationPool.Application.Features.MainHierarchy.Services;
using Aban360.LocationPool.Domain.Features.MainHierarchy.Dto.Queries;
using Aban360.LocationPool.Domain.Features.MainHierarchy.Entities;
using Aban360.LocationPool.Persistence.Features.MainHierarchy.Queries.Contracts;
using Aban360.MeterPool.Application.Features.Reading.Handlers.Queries.Contracts;
using Aban360.MeterPool.Domain.Features.Reading.Dtos.Queries;
using Aban360.MeterPool.Persistence.Features.Reading.Queries.Contracts;
using Aban360.ReportPool.Domain.Base;

namespace Aban360.MeterPool.Application.Features.Reading.Handlers.Queries.Implementataions
{
    internal sealed class ReadingCartableGetHandler : IReadingCartableGetHandler
    {
        private readonly ICommonZoneService _zoneService;
        private readonly ITrackingQueryService _trackingQueryService;
        private readonly IReadingBoundService _readingBoundService;
        private readonly IBoundQueryService _boundQueryService;
        private readonly IBlockQueryService _blockQueryService;
        private static string _readingCartableTitle = ReportLiterals.ReadingCartable;
        private static string _boundCartableTitle = ReportLiterals.BoundCartable;
        private static string _blockCartableTitle = ReportLiterals.BlockCartable;
        public ReadingCartableGetHandler(ICommonZoneService zoneService, ITrackingQueryService trackingQueryService, IReadingBoundService readingBoundService, IBoundQueryService boundQueryService, IBlockQueryService blockQueryService)
        {
            _zoneService = zoneService;
            _zoneService.NotNull(nameof(zoneService));

            _trackingQueryService = trackingQueryService;
            _trackingQueryService.NotNull(nameof(trackingQueryService));

            _readingBoundService = readingBoundService;
            _readingBoundService.NotNull(nameof(readingBoundService));

            _boundQueryService = boundQueryService;
            _boundQueryService.NotNull(nameof(boundQueryService));

            _blockQueryService = blockQueryService;
            _blockQueryService.NotNull(nameof(blockQueryService));
        }

        public async Task<ReportOutput<MeterReadingCartableHeaderOutputDto, MeterReadingCartableDataOutputDto>> Handle(MeterReadingCartableInputDto inputDto, IAppUser appUser, CancellationToken cancellationToken)
        {
            IEnumerable<int> myZoneIds = await _zoneService.GetMyZoneIds(appUser);
            MeterReadingCartableGetDto cartableInputDto = new(inputDto.FromReadingNumber, inputDto.ToReadingNumber, myZoneIds);
            IEnumerable<MeterReadingCartableDataOutputDto> data = await _trackingQueryService.Get(cartableInputDto);
            MeterReadingCartableHeaderOutputDto header = new()
            {
                FromReadingNumber = inputDto.FromReadingNumber,
                ToReadingNumber = inputDto.ToReadingNumber,
                RecordCount = data?.Count() ?? 0,
                CustomerCount = data?.Sum(d => d.OverallCustomerCount) ?? 0,
                Title = _readingCartableTitle,
            };

            ReportOutput<MeterReadingCartableHeaderOutputDto, MeterReadingCartableDataOutputDto> result = new(_readingCartableTitle, header, data);
            return result;
        }
        public async Task<ReportOutput<BoundByConditionGetDto, ReadingBoundGetDto>> ReadingBoundByZoneIdAsync(BoundByConditionGetDto inputDto, CancellationToken cancellationToken)
        {
            ICollection<ReadingBoundGetDto> readingBoundList = await _readingBoundService.GetByZoneIdAsync(inputDto.ZoneId, cancellationToken);
            IEnumerable<BoundGetDto> boundList = await _boundQueryService.Get(inputDto);
            foreach (var item in readingBoundList)
            {
                if (boundList.Select(b => b.ReadingBoundId).Contains(item.Id))
                {
                    item.IsGenerated = true;
                }
            }

            ReportOutput<BoundByConditionGetDto, ReadingBoundGetDto> result = new("لیست محدوده‌ها", inputDto, readingBoundList);
            return result;
        }
        public async Task<ReportOutput<MeterReadingToBeGeneratedHeaderOutputDto, MeterReadingToBeGeneratedDataOutputDto>> GetToBeGeneratedAsync(int zoneId, CancellationToken cancellationToken)
        {
            IEnumerable<MeterReadingToBeGeneratedDataOutputDto> data = await _boundQueryService.GetCartable(zoneId);
            MeterReadingToBeGeneratedHeaderOutputDto header = new()
            {
                MinReadingNumber = data?.Min(bound => bound.ToReadingNumber) ?? string.Empty,
                MaxReadingNumber = data?.Max(bound => bound.FromReadingNumber) ?? string.Empty,
                FinishedCount = data?.Sum(bound => bound.FinishedCount) ?? 0,
                NotFinishedCount = data?.Sum(bound => bound.NotFinishedCount) ?? 0,
                BlockCount = data?.Sum(bound => bound.BlockCount) ?? 0,
                BoundCount = data?.Count() ?? 0,
                RecordCount = data?.Count() ?? 0,
                Title = _boundCartableTitle,
            };

            ReportOutput<MeterReadingToBeGeneratedHeaderOutputDto, MeterReadingToBeGeneratedDataOutputDto> result = new(_boundCartableTitle, header, data);
            return result;
        }
        public async Task<ReportOutput<BlockByLastStepGetHeaderOutputDto, BlockByLastStepGetDataOutputDto>> GetBlockCartableAsync(Guid boundId, CancellationToken cancellationToken)
        {
            IEnumerable<BlockByLastStepGetDataOutputDto> data = await _blockQueryService.GetByBoundId(boundId);
            BlockByLastStepGetHeaderOutputDto header = new()
            {
                MinReadingNumber = data?.Min(block => block.ToReadingNumber) ?? string.Empty,
                MaxReadingNumber = data?.Max(block => block.FromReadingNumber) ?? string.Empty,
                RecordCount = data?.Count() ?? 0,
                Title= _blockCartableTitle
            };

            ReportOutput<BlockByLastStepGetHeaderOutputDto, BlockByLastStepGetDataOutputDto> result = new(_blockCartableTitle, header, data);
            return result;
        }
    }
}
