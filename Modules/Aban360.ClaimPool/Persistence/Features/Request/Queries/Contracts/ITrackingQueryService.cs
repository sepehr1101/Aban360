using Aban360.ClaimPool.Domain.Features.Request.Dto.Queries;

namespace Aban360.ClaimPool.Persistence.Features.Request.Queries.Contracts
{
    public interface ITrackingQueryService
    {
        Task<TrackingOutputDto?> GetFirstStep(int trackNumber, bool hasException = true);
        Task<TrackingOutputDto> Get(Guid trackId);
        Task<TrackingOutputDto> GetLatest(string billId);
        Task<bool> ExistsByBillIdAndTrackNumber(string billId, int trackNumber);
        Task<TrackingOutputDto> GetLatest(int trackNumber, bool hasException = true);
        Task<TrackingOutputDto?> GetLatest(int trackNumber, int statusId, bool hasException = true);
        Task<TrackingOutputDto> GetSecondToLatest(int trackNumber);
        Task<IEnumerable<TrackingOutputDto>> GetByStatus(TrackingByStatusInputDto input);
        Task<IEnumerable<TrackingKartableDataOutputDto>> GetAllOpenRequest(IEnumerable<int> zoneIds, IEnumerable<int> statusIds);
        Task<IEnumerable<TrackingKartableDataOutputDto>> GetAllArchivedRequest();
        Task<IEnumerable<UnconfirmedRequestDataOutputDto>> GetUnconfirmedRequestByZoneId(int zoneId);
        Task<IEnumerable<AssessmentDuplicateDetailDataOutputDto>> Get(AssessmentDuplicateInputDto input);
    }
}
