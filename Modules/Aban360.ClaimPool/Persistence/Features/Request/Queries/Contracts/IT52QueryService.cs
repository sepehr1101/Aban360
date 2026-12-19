using Aban360.Common.BaseEntities;

namespace Aban360.ClaimPool.Persistence.Features.Request.Queries.Contracts
{
    public interface IT52QueryService
    {
        Task<string> Get(ZoneIdAndCustomerNumber input);
        Task<string> GetForAssignment(ZoneIdAndCustomerNumber input, System.Data.IDbConnection connection, System.Data.IDbTransaction transaction, CancellationToken cancellationToken);
        Task<string> Get(int zoneId);
    }
}
