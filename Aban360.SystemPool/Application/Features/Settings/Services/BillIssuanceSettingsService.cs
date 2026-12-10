using Aban360.Common.ApplicationUser;
using Aban360.SystemPool.Domain.Features.Settings.Dto.Output;
using Aban360.SystemPool.Domain.Features.Settings.Exceptions;
using Aban360.SystemPool.Persistence.Features.Settings.Contracts;

namespace Aban360.SystemPool.Application.Features.Settings.Services;

public interface IBillIssuanceSettingsService
{
    Task<BillIssuanceSettings> GetAsync(CancellationToken cancellationToken);
    Task<BillIssuanceSettings> UpdateAsync(BillIssuanceSettings settings, IAppUser user, CancellationToken cancellationToken);
    Task EnsureEnabledAsync(bool isBatch, CancellationToken cancellationToken);
}

internal sealed class BillIssuanceSettingsService(IBillIssuanceSettingsStore store) : IBillIssuanceSettingsService
{
    public Task<BillIssuanceSettings> GetAsync(CancellationToken cancellationToken) => store.GetAsync(cancellationToken);

    public Task<BillIssuanceSettings> UpdateAsync(
        BillIssuanceSettings settings, IAppUser user, CancellationToken cancellationToken) =>
        store.UpdateAsync(settings, user, cancellationToken);

    public async Task EnsureEnabledAsync(bool isBatch, CancellationToken cancellationToken)
    {
        BillIssuanceSettings settings = await store.GetAsync(cancellationToken);
        if (!(isBatch ? settings.EnableBatch : settings.EnableSingle))
        {
            throw new BillIssuanceDisabledException(isBatch
                ? "صدور قبض جمعی غیرفعال است."
                : "صدور قبض تکی غیرفعال است.");
        }
    }
}
