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
        private static string _title = ReportLiterals.ReadingCartable;
        public ReadingCartableGetHandler(ICommonZoneService zoneService, ITrackingQueryService trackingQueryService, IReadingBoundService readingBoundService, IBoundQueryService boundQueryService)
        {
            _zoneService = zoneService;
            _zoneService.NotNull(nameof(zoneService));

            _trackingQueryService = trackingQueryService;
            _trackingQueryService.NotNull(nameof(trackingQueryService));

            _readingBoundService = readingBoundService;
            _readingBoundService.NotNull(nameof(readingBoundService));

            _boundQueryService = boundQueryService;
            _boundQueryService.NotNull(nameof(boundQueryService));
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
                Title = _title,
            };

            ReportOutput<MeterReadingCartableHeaderOutputDto, MeterReadingCartableDataOutputDto> result = new(_title, header, data);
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
    }
}
