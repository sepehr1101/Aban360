using Aban360.Common.Contracts;

using Aban360.Common.BaseEntities;

namespace Aban360.ClaimPool.Persistence.Features.Request.Queries.Contracts
{
    public interface IRequestStatusQueryService : IKartableStatusQueryService
    {
        Task<IEnumerable<NumericDictionary>> GetKartableStatusesAsync(CancellationToken cancellationToken);
    }
}
