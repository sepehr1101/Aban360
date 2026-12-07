using System.Data;
using Aban360.Common.Exceptions;
using Aban360.OldCalcPool.Application.Features.Processing.Handlers.Commands.Implementations;
using Aban360.OldCalcPool.Domain.Features.Processing.Dto.Commands;
using Aban360.OldCalcPool.Domain.Features.Processing.Dto.Queries.Input;
using Aban360.OldCalcPool.Domain.Features.Processing.Dto.Queries.Output;
using Aban360.OldCalcPool.Persistence.Features.Processing.Queries.Implementations;
using DNTPersianUtils.Core;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.Logging;
using static Aban360.OldCalcPool.Persistence.Features.Processing.Queries.Implementations.DiscountRepairStore;

namespace Aban360.OldCalcPool.Application.Features.Processing.Services;

public interface IDiscountRepairService
{
    Task<Guid> CreatePreview(DiscountRepairRequest request, Guid userId, CancellationToken token);
    Task<bool> Approve(Guid id, Guid userId, CancellationToken token);
    Task<DiscountRepairRun?> Find(Guid id, Guid userId, CancellationToken token);
    Task<IEnumerable<DiscountRepairSummary>> GetSummary(Guid id, CancellationToken token);
    Task<IReadOnlyList<DiscountRepairItem>> ReadItems(Guid id, long after, int take, string? database, CancellationToken token);
    Task Preview(Guid id, CancellationToken token);
    Task Apply(Guid id, CancellationToken token);
    Task Restore(Guid id, string? database, CancellationToken token);
}

internal sealed class DiscountRepairService(DiscountRepairStore store, OldTariffEngine engine, ILogger<DiscountRepairService> logger)
    : IDiscountRepairService
{
    public async Task<Guid> CreatePreview(DiscountRepairRequest request, Guid userId, CancellationToken token)
    {
        Guid id = Guid.NewGuid();
        await using SqlConnection connection = store.Connection();
        await CreateRun(connection, new DiscountRepairRun(id, userId, request.FromDate, request.ToDate, request.ZoneId, "Pending"), token);
        return id;
    }

    public async Task<bool> Approve(Guid id, Guid userId, CancellationToken token)
    {
        await using SqlConnection connection = store.Connection();
        return await DiscountRepairStore.Approve(connection, id, userId, token) == 1;
    }

    public async Task<DiscountRepairRun?> Find(Guid id, Guid userId, CancellationToken token)
    {
        await using SqlConnection connection = store.Connection();
        DiscountRepairRun? run = await GetRun(connection, id, token);
        return run?.RequestedBy == userId ? run : null;
    }

    public async Task<IEnumerable<DiscountRepairSummary>> GetSummary(Guid id, CancellationToken token)
    {
        await using SqlConnection connection = store.Connection();
        return await Summary(connection, id, token);
    }

    public async Task<IReadOnlyList<DiscountRepairItem>> ReadItems(Guid id, long after, int take, string? database, CancellationToken token)
    {
        await using SqlConnection connection = store.Connection();
        IEnumerable<ItemRow> items = await GetItems(connection, id, after, take, database, false, token);
        return items.Select(row => row.ToDto()).ToArray();
    }

    public Task Preview(Guid id, CancellationToken token) =>
        WithRunLock(id, token, async (connection, run) =>
        {
            if (run.Status is not ("Pending" or "Previewing" or "PreviewFailed"))
            {
                return;
            }

            try
            {
                await SetStatus(connection, id, "Previewing", token);
                string[] databases = await store.GetDatabases(connection, run.ZoneId, token);
                if (databases.Length == 0)
                {
                    await SetStatus(connection, id, "NoDatabases", token);
                    return;
                }

                foreach (string database in databases)
                {
                    await ScanDatabase(connection, run, database, token);
                }
                await SetStatus(connection, id, "Ready", token);
            }
            catch (Exception) when (!token.IsCancellationRequested)
            {
                await SetStatus(connection, id, "PreviewFailed", token);
                throw;
            }
        });

    private async Task ScanDatabase(SqlConnection connection, DiscountRepairRun run, string database, CancellationToken token)
    {
        List<DiscountRepairItem> results = [];
        try
        {
            IEnumerable<Candidate> candidates = await GetCandidates(connection, database, run, null, null, token);
            foreach (Candidate candidate in candidates)
            {
                results.Add(await Evaluate(connection, database, candidate, null, token));
            }
        }
        catch (SqlException exception) when (!token.IsCancellationRequested)
        {
            logger.LogError(exception, "Discount repair preview {RunId} failed to read {Database}", run.Id, database);
            await SaveScan(connection, run.Id, database, "DatabaseReadFailed", [], token);
            return;
        }
        await SaveScan(connection, run.Id, database, null, results, token);
    }

    public Task Apply(Guid id, CancellationToken token) =>
        WithRunLock(id, token, async (connection, run) =>
        {
            if (run.Status != "Applying")
            {
                return;
            }

            long after = 0;
            bool hadError = false;
            Dictionary<string, bool> backups = new(StringComparer.Ordinal);
            while (true)
            {
                ItemRow[] batch = (await GetItems(connection, id, after, 250, null, true, token)).ToArray();
                if (batch.Length == 0)
                {
                    break;
                }
                foreach (ItemRow row in batch)
                {
                    bool regionalAlreadyApplied = row.Status == "Applied";
                    bool backupAvailable = regionalAlreadyApplied;
                    if (!regionalAlreadyApplied && !backups.TryGetValue(row.DatabaseName, out backupAvailable))
                    {
                        try
                        {
                            await CreateBackup(connection, id, row.DatabaseName, token);
                            backupAvailable = true;
                        }
                        catch (SqlException exception) when (!token.IsCancellationRequested)
                        {
                            logger.LogError(exception, "Discount repair run {RunId} failed to back up {Database}", id, row.DatabaseName);
                        }
                        backups.Add(row.DatabaseName, backupAvailable);
                    }

                    if (!backupAvailable)
                    {
                        await SetItemStatus(connection, row.Id, "ApplyError", "BackupFailed", null, token);
                        hadError = true;
                        continue;
                    }
                    try
                    {
                        bool completed = await ApplyItem(connection, run, row.ToDto(), token);
                        hadError |= !completed;
                    }
                    catch (SqlException exception) when (!token.IsCancellationRequested)
                    {
                        logger.LogError(exception, "Discount repair preview {RunId} failed to apply item {ItemId}", id, row.Id);
                        await SetItemStatus(connection, row.Id, regionalAlreadyApplied ? "Applied" : "ApplyError",
                            "DatabaseWriteFailed", null, token);
                        hadError = true;
                    }
                }
                after = batch[^1].Id;
            }
            await SetStatus(connection, id, hadError ? "ApplyIncomplete" : "Applied", token);
        });

    private async Task<bool> ApplyItem(SqlConnection connection, DiscountRepairRun run, DiscountRepairItem item, CancellationToken token)
    {
        await using SqlTransaction transaction = (SqlTransaction)await connection.BeginTransactionAsync(IsolationLevel.Serializable, token);
        bool regionalAlreadyApplied = item.Status == "Applied";
        DiscountRepairAmounts? amounts = item.Amounts;
        decimal? billedAmount;

        if (regionalAlreadyApplied)
        {
            billedAmount = amounts is not null && amounts.Total == item.OriginalTotal && item.CalculatedTotal == item.OriginalTotal
                && await HasBackup(connection, run.Id, item.DatabaseName, transaction, token)
                ? await GetAppliedRegionalBillAmount(connection, run.Id, item, amounts, transaction, token)
                : null;
        }
        else
        {
            Candidate[] candidates = (await GetCandidates(connection, item.DatabaseName, run, item, transaction, token)).ToArray();
            if (candidates.Length != 1 || !candidates[0].IsUnique || candidates[0].OriginalTotal != item.OriginalTotal)
            {
                await transaction.RollbackAsync(token);
                await SetItemStatus(connection, item.Id, "Changed", "CandidateChanged", null, token);
                return true;
            }

            Candidate candidate = candidates[0];
            DiscountRepairItem recalculated = await Evaluate(connection, item.DatabaseName, candidate, transaction, token);
            if (recalculated.Status != "Eligible" || recalculated.CalculatedTotal != item.CalculatedTotal || recalculated.Amounts != amounts)
            {
                await transaction.RollbackAsync(token);
                await SetItemStatus(connection, item.Id, "Changed", recalculated.Reason ?? "PreviewChanged", null, token);
                return true;
            }

            if (amounts is null || !await WriteAmounts(connection, run.Id, item, amounts, transaction, token))
            {
                await transaction.RollbackAsync(token);
                await SetItemStatus(connection, item.Id, "Changed", "WriteVerificationFailed", null, token);
                return true;
            }

            billedAmount = candidate.BilledAmount;
        }

        if (amounts is null || billedAmount is null ||
            !await WriteWarehouseAmounts(connection, item, billedAmount.Value, amounts, transaction, token))
        {
            await transaction.RollbackAsync(token);
            await SetItemStatus(connection, item.Id, regionalAlreadyApplied ? "Applied" : "ApplyError",
                billedAmount is null ? "WarehouseSourceChanged" : "WarehouseBillConflict", null, token);
            return false;
        }

        await SetItemStatus(connection, item.Id, "Applied", null, transaction, token);
        await transaction.CommitAsync(token);
        return true;
    }

    public Task Restore(Guid id, string? database, CancellationToken token) =>
        WithRunLock(id, token, async (connection, run) =>
        {
            if (!run.CanRestore)
            {
                return;
            }

            await SetStatus(connection, id, "Restoring", token);
            long after = 0;
            while (true)
            {
                ItemRow[] batch = (await GetItems(connection, id, after, 250, database, false, token, forRestore: true)).ToArray();
                if (batch.Length == 0)
                {
                    break;
                }
                foreach (ItemRow row in batch)
                {
                    try
                    {
                        await RestoreItem(connection, id, row.ToDto(), token);
                    }
                    catch (SqlException exception) when (!token.IsCancellationRequested)
                    {
                        logger.LogError(exception, "Discount repair run {RunId} failed to restore item {ItemId}", id, row.Id);
                        await SetItemStatus(connection, row.Id, "RestoreError", "DatabaseWriteFailed", null, token);
                    }
                }
                after = batch[^1].Id;
            }
            IEnumerable<DiscountRepairSummary> summary = await Summary(connection, id, token);
            string status = summary.Any(group => group.Status is "RestoreConflict" or "RestoreError") ? "RestoreIncomplete"
                : summary.Any(group => group.Status == "Applied") ? "RestorePartial" : "Restored";
            await SetStatus(connection, id, status, token);
        });

    private static async Task RestoreItem(SqlConnection connection, Guid runId, DiscountRepairItem item, CancellationToken token)
    {
        await using SqlTransaction transaction = (SqlTransaction)await connection.BeginTransactionAsync(IsolationLevel.Serializable, token);
        if (item.Amounts is null || !await HasBackup(connection, runId, item.DatabaseName, transaction, token))
        {
            await SetItemStatus(connection, item.Id, "RestoreConflict", "BackupMissing", transaction, token);
            await transaction.CommitAsync(token);
            return;
        }

        if (!await RestoreAmounts(connection, runId, item, item.Amounts, transaction, token))
        {
            await transaction.RollbackAsync(token);
            await SetItemStatus(connection, item.Id, "RestoreConflict", "RestoreDataChanged", null, token);
            return;
        }

        if (!await RestoreWarehouseAmounts(connection, item, item.Amounts, transaction, token))
        {
            await transaction.RollbackAsync(token);
            await SetItemStatus(connection, item.Id, "RestoreConflict", "WarehouseRestoreConflict", null, token);
            return;
        }

        await SetItemStatus(connection, item.Id, "Restored", null, transaction, token);
        await transaction.CommitAsync(token);
    }

    private async Task<DiscountRepairItem> Evaluate(SqlConnection connection, string database, Candidate candidate, SqlTransaction? transaction,
        CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        DiscountRepairItem result = new(0, database, candidate.ZoneId, candidate.CustomerNumber, candidate.BillId, candidate.PaymentId,
            candidate.RegisterDate, candidate.OriginalTotal, null, null, "Skipped", null);
        if (!candidate.IsUnique)
        {
            return result with { Reason = "AmbiguousBillLink" };
        }
        if (candidate.RegisterDate.ToGregorianDateOnly() is not DateOnly registerDate ||
            candidate.PreviousDate.ToGregorianDateOnly() is not DateOnly previousDate ||
            candidate.CurrentDate.ToGregorianDateOnly() is not DateOnly currentDate ||
            previousDate >= currentDate || currentDate > registerDate ||
            candidate.PreviousNumber is not int previousNumber || candidate.CurrentNumber is not int currentNumber ||
            candidate.CounterStateCode is not int counterState || !candidate.Consumption.HasValue || !candidate.BilledAmount.HasValue)
        {
            return result with { Reason = "IncompleteBillHistory" };
        }

        HistoricalReading[] readings = (await GetReadings(connection, candidate, registerDate.ToDateTime(TimeOnly.MinValue), transaction, token)).ToArray();
        if (readings.Length != 1)
        {
            return result with { Reason = readings.Length == 0 ? "MissingReadingSnapshot" : "AmbiguousReadingSnapshot" };
        }

        HistoricalReading reading = readings[0];
        DateOnly firstDay = DateOnly.FromDateTime(reading.InsertDateTime);
        if (!MatchesRecordedAmount(reading.DiscountSum, candidate.OriginalTotal))
        {
            return result with { Reason = "ReadingDiscountMismatch" };
        }
        if (!MatchesRecordedAmount(reading.SumItems, candidate.BilledAmount.Value) ||
            !MatchesRecordedAmount(reading.Consumption, candidate.Consumption.Value))
        {
            return result with { Reason = "ReadingBillMismatch" };
        }
        if (reading.HouseholdNumber is > 0 &&
            (reading.HouseholdDate.ToGregorianDateOnly() is not DateOnly householdDate ||
             (householdDate.AddYears(1) >= firstDay && householdDate.AddYears(1) < registerDate)))
        {
            return result with { Reason = "UncertainHouseholdHistory" };
        }

        IEnumerable<HistoricalTag> history = await GetTags(connection, candidate.BillId, transaction, token);
        IReadOnlyCollection<int>? tags = GetHistoricalTags(history, firstDay, registerDate);
        if (tags is null)
        {
            return result with { Reason = "UncertainTagHistory" };
        }

        MeterImaginaryInputDto input = new()
        {
            CustomerInfo = reading with { CounterStateCode = counterState },
            MeterPreviousData = new MeterInfoByPreviousDataInputDto
            {
                BillId = candidate.BillId, PreviousDateJalali = candidate.PreviousDate!, CurrentDateJalali = candidate.CurrentDate!,
                PreviousNumber = previousNumber, CurrentMeterNumber = currentNumber, CounterStateCode = counterState,
            },
        };
        try
        {
            AbBahaCalculationDetails calculation = await engine.ReplayDiscount(input, registerDate, tags);
            return MatchCalculation(result, calculation, candidate.Consumption.Value);
        }
        catch (Exception exception) when (exception is TariffCalcException or InvalidBillCommandException or
                                           DivideByZeroException or OverflowException or ArgumentOutOfRangeException)
        {
            logger.LogWarning(exception, "Cannot replay discount for {Database}/{CustomerNumber}/{Date}", database,
                candidate.CustomerNumber, candidate.RegisterDate);
            return result with { Reason = "CalculationFailed" };
        }
    }

    internal static DiscountRepairItem MatchCalculation(DiscountRepairItem result, AbBahaCalculationDetails calculation, decimal consumption)
    {
        decimal total = (decimal)calculation.DiscountSum;
        DiscountRepairAmounts amounts = new((decimal)calculation.AbBahaDiscount,
            (decimal)calculation.FazelabDiscount + (decimal)calculation.HotSeasonFazelabDiscount,
            (decimal)calculation.AbonmanAbDiscount, (decimal)calculation.AbonmanFazelabDiscount, (decimal)calculation.MaliatDiscount,
            (decimal)calculation.HotSeasonDiscount, (decimal)calculation.BoodjeDiscount, (decimal)calculation.JavaniDiscount,
            (decimal)calculation.AvarezDiscount);
        result = result with { CalculatedTotal = total, Amounts = amounts };
        string? reason = (decimal)calculation.Consumption != consumption ? "ConsumptionMismatch"
            : total != result.OriginalTotal ? "DiscountTotalMismatch"
            : amounts.Total != result.OriginalTotal ? "ItemizedTotalMismatch"
            : amounts is { AbBaha: 0, FasBaha: 0, AbonAb: 0, AbonFas: 0, Shahrdari: 0, ZaribFasl: 0, Bodjeh: 0 } ? "NoRegionalItems"
            : null;
        return result with { Status = reason is null ? "Eligible" : "Skipped", Reason = reason };
    }

    private static bool MatchesRecordedAmount(double value, decimal recorded) =>
        value is > -1e28 and < 1e28 && (decimal)value == recorded;

    internal static IReadOnlyCollection<int>? GetHistoricalTags(IEnumerable<HistoricalTag> history, DateOnly firstDay, DateOnly lastDay)
    {
        HashSet<int> tags = [];
        foreach (HistoricalTag tag in history)
        {
            if (tag.CreatedAt is not DateTime created ||
                (!string.IsNullOrWhiteSpace(tag.Expiry) && !tag.Expiry.ToGregorianDateOnly().HasValue))
            {
                return null;
            }
            DateOnly createdDay = DateOnly.FromDateTime(created);
            DateOnly? deletedDay = tag.DeletedAt is DateTime deleted ? DateOnly.FromDateTime(deleted) : null;
            DateOnly? expiryDay = tag.Expiry.ToGregorianDateOnly();

            // Create timestamps are UTC. Leave a one-day margin around the possible local calculation dates.
            if (createdDay > lastDay.AddDays(1) || deletedDay < firstDay || expiryDay <= firstDay)
            {
                continue;
            }
            if (createdDay >= firstDay.AddDays(-1) || deletedDay <= lastDay || expiryDay <= lastDay)
            {
                return null;
            }
            tags.Add(tag.TagId);
        }
        return tags;
    }

    private async Task WithRunLock(Guid id, CancellationToken token, Func<SqlConnection, DiscountRepairRun, Task> work)
    {
        await using SqlConnection connection = store.Connection();
        await connection.OpenAsync(token);
        await LockRun(connection, id, token);
        try
        {
            DiscountRepairRun? run = await GetRun(connection, id, token);
            if (run is not null)
            {
                await work(connection, run);
            }
        }
        finally
        {
            if (connection.State == ConnectionState.Open)
            {
                await UnlockRun(connection, id);
            }
        }
    }
}
