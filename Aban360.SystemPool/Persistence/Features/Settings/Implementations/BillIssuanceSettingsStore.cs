using Aban360.Common.ApplicationUser;
using Aban360.Common.Db.Dapper;
using Aban360.Common.Db.Services;
using Aban360.SystemPool.Domain.Features.Settings.Dto.Output;
using Aban360.SystemPool.Persistence.Features.Settings.Contracts;
using Dapper;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.Configuration;

namespace Aban360.SystemPool.Persistence.Features.Settings.Implementations;

internal sealed class BillIssuanceSettingsStore(
    IConfiguration configuration,
    IOpLogCommandService opLog) : AbstractBaseConnection(configuration), IBillIssuanceSettingsStore
{
    public async Task<BillIssuanceSettings> GetAsync(CancellationToken cancellationToken)
    {
        await using SqlConnection connection = _sqlConnection;
        return await connection.QuerySingleAsync<BillIssuanceSettings>(
            new CommandDefinition(GetSettingsSql(), cancellationToken: cancellationToken));
    }

    public async Task<BillIssuanceSettings> UpdateAsync(
        BillIssuanceSettings settings, IAppUser user, CancellationToken cancellationToken)
    {
        BillIssuanceSettings previous = await SaveSettingsAsync(settings, user, cancellationToken);
        if (previous != settings)
        {
            await opLog.Insert(
                $"تغییر تنظیمات صدور قبض | تکی: {previous.EnableSingle} به {settings.EnableSingle} | جمعی: {previous.EnableBatch} به {settings.EnableBatch}",
                user);
        }
        return settings;
    }

    private async Task<BillIssuanceSettings> SaveSettingsAsync(
        BillIssuanceSettings settings, IAppUser user, CancellationToken cancellationToken)
    {
        await using SqlConnection connection = _sqlConnection;
        await connection.OpenAsync(cancellationToken);
        await using SqlTransaction transaction = (SqlTransaction)await connection.BeginTransactionAsync(cancellationToken);
        BillIssuanceSettings previous = await connection.QuerySingleAsync<BillIssuanceSettings>(
            new CommandDefinition(GetSettingsForUpdateSql(), transaction: transaction, cancellationToken: cancellationToken));

        if (previous != settings)
        {
            await connection.ExecuteAsync(new CommandDefinition(
                UpdateSettingsAndHistorySql(), new { settings.EnableSingle, settings.EnableBatch, user.UserId }, transaction,
                cancellationToken: cancellationToken));
        }

        await transaction.CommitAsync(cancellationToken);
        return previous;
    }

    private static string GetSettingsSql() => """
        SELECT EnableSingle, EnableBatch
        FROM [SystemPool].BillIssuanceSettings
        WHERE Id = 1;
        """;

    private static string GetSettingsForUpdateSql() => """
        SELECT EnableSingle, EnableBatch
        FROM [SystemPool].BillIssuanceSettings WITH (UPDLOCK, HOLDLOCK)
        WHERE Id = 1;
        """;

    private static string UpdateSettingsAndHistorySql() => """
        UPDATE [SystemPool].BillIssuanceSettings
        SET EnableSingle = @EnableSingle, EnableBatch = @EnableBatch
        OUTPUT deleted.EnableSingle, deleted.EnableBatch, inserted.EnableSingle, inserted.EnableBatch,
               @UserId, SYSUTCDATETIME()
        INTO [SystemPool].BillIssuanceSettingsHistory
            (PreviousEnableSingle, PreviousEnableBatch, EnableSingle, EnableBatch, ChangedBy, ChangedAtUtc)
        WHERE Id = 1;
        """;
}
