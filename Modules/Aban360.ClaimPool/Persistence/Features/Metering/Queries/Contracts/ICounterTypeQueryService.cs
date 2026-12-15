using Aban360.Common.BaseEntities;

namespace Aban360.ClaimPool.Persistence.Features.Metering.Queries.Contracts
{
    public interface ICounterTypeQueryService
    {
        Task<IEnumerable<NumericDictionary>> Get();
        Task<NumericDictionary> Get(int id, bool hasException);

    }
}
