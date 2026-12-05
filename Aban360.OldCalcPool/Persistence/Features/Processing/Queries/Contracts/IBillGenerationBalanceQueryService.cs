using Aban360.Common.BaseEntities;

namespace Aban360.OldCalcPool.Persistence.Features.Processing.Queries.Contracts
{
    public interface IBillGenerationBalanceQueryService
    {
        Task<double> GetMembersBedBes(ZoneIdAndCustomerNumber input);
    }
}
