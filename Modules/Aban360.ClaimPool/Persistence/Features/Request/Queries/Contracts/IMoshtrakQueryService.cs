using Aban360.ClaimPool.Domain.Constants;
using Aban360.ClaimPool.Domain.Features.Request.Dto.Queries;
using Aban360.Common.BaseEntities;

namespace Aban360.ClaimPool.Persistence.Features.Request.Queries.Contracts
{
    public interface IMoshtrakQueryService
    {
        Task CheckOpenRequest(string nationalCode, int zoneId);
        Task CheckOpenRequest(int customerNumber, int zoneId);
        Task<IEnumerable<MoshtrakOutputDto>> Get(MoshtrakGetDto inputDto, MoshtrakSearchTypeEnum searchType, bool hasException = true);
        Task<IEnumerable<MoshtrakOutputDto>> GetValid(MoshtrakGetDto inputDto, MoshtrakSearchTypeEnum searchType, bool hasException = true);
        Task<MoshtrakOutputDto> Get(int id, int zoneId);
        Task<MoshtrakOutputDto?> GetPreviousFinalizedCalculationAsync(int zoneId, int customerNumber, int trackNumber);
        Task<IEnumerable<PreviousRequestGetDto>> GetAllRequestByCustomerNumber(ZoneIdAndCustomerNumber inputDto);
        Task<RequestBasicInfoGetDto> GetBasicInfo(int trackNumber, int zoneId);
    }
}
