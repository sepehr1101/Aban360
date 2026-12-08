using Aban360.ClaimPool.Domain.Constants;
using Aban360.Common.BaseEntities;
using Aban360.Common.Contracts;

namespace Aban360.ClaimPool.Persistence.Features.Land.Queries.Contracts
{
    public interface IT51QueryService : ILegacyZoneLookup
    {
        Task<IEnumerable<NumericDictionary>> Get(int regionId);
        Task<NumericDictionary> Get(int id, bool hasException);
        Task<string?> GetAddress(int id, bool hasException);
        Task<SewageStateEnum> GetSewageState(int zoneId, bool hasException);
    }
}
