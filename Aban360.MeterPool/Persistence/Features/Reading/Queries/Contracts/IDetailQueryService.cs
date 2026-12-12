using Aban360.MeterPool.Domain.Features.Reading.Dtos.Queries;

namespace Aban360.MeterPool.Persistence.Features.Reading.Queries.Contracts
{
    public interface IDetailQueryService
    {
        Task<IEnumerable<DetailGetDto>> Get();
        Task<IEnumerable<DetailGetDto>> Get(Guid id);
        Task<IEnumerable<DetailGetDto>> Get(IEnumerable<Guid> ids);
        Task<IEnumerable<DetailGetDto>> GetByTrackIds(IEnumerable<Guid> ids);
        Task<IEnumerable<DetailGetDto>> GetByTrackId(Guid id);
        Task<IEnumerable<DetailGetDto>> GetUnComplete(long trackNumber);
        Task<IEnumerable<DetailByCounterReaderGetDto>> GetByBoundId(Guid id);
    }
}
