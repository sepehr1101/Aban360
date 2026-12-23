using Aban360.ClaimPool.Domain.Features.Land.Dto.Queries;

namespace Aban360.ClaimPool.Persistence.Features.Land.Queries.Contracts;

// The historical handlers read only the JSON array index. The current query
// returns that same index along with the personnel details. Keep this adapter
// in the smoke-test assembly so production does not regain a retired method.
internal static class LegacyConCompanyQueryExtensions
{
    internal static async Task<int> GetPersonnelIndex(this IConCompanyQueryService query, int companyId, Guid personnelId)
    {
        ConCompanyPersonnelPersonalGetDto personnel = await query.GetPersonnelById(companyId, personnelId);
        return personnel.Index;
    }
}
