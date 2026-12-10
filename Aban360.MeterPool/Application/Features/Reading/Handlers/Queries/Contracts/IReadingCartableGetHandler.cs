using Aban360.Common.ApplicationUser;
using Aban360.Common.BaseEntities;
using Aban360.LocationPool.Domain.Features.MainHierarchy.Dto.Queries;
using Aban360.MeterPool.Domain.Features.Reading.Dtos.Queries;

namespace Aban360.MeterPool.Application.Features.Reading.Handlers.Queries.Contracts
{
    public interface IReadingCartableGetHandler
    {
        Task<ReportOutput<MeterReadingCartableHeaderOutputDto, MeterReadingCartableDataOutputDto>> Handle(MeterReadingCartableInputDto inputDto, IAppUser appUser, CancellationToken cancellationToken);
        Task<ReportOutput<BoundByConditionGetDto, ReadingBoundGetDto>> ReadingBoundByZoneIdAsync(BoundByConditionGetDto inputDto, CancellationToken cancellationToken);
        Task<ReportOutput<MeterReadingToBeGeneratedHeaderOutputDto, MeterReadingToBeGeneratedDataOutputDto>> GetToBeGeneratedAsync(int zoneId, CancellationToken cancellationToken);
        Task<ReportOutput<BlockByLastStepGetHeaderOutputDto, BlockByLastStepGetDataOutputDto>> GetBlockCartableAsync(Guid boundId, CancellationToken cancellationToken);
    }
}
