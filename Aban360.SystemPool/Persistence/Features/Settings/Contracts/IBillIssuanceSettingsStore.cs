using Aban360.Common.ApplicationUser;
using Aban360.SystemPool.Domain.Features.Settings.Dto.Output;

namespace Aban360.SystemPool.Persistence.Features.Settings.Contracts;

internal interface IBillIssuanceSettingsStore
{
    Task<BillIssuanceSettings> GetAsync(CancellationToken cancellationToken);
    Task<BillIssuanceSettings> UpdateAsync(BillIssuanceSettings settings, IAppUser user, CancellationToken cancellationToken);
}
