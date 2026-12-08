using System.Data;
using Aban360.OldCalcPool.Application.Features.Processing.Services;
using Aban360.OldCalcPool.Domain.Features.Processing.Dto.Commands;
using Aban360.OldCalcPool.Domain.Features.Processing.Dto.Queries.Output;
using Aban360.OldCalcPool.Persistence.Extensions;
using Aban360.OldCalcPool.Persistence.Features.Processing.Queries.Implementations;
using Dapper;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;
using static Aban360.OldCalcPool.Persistence.Features.Processing.Queries.Implementations.DiscountRepairStore;

internal static class DiscountRepairTests
{
    private static readonly long[] ExpectedWarehouseAmounts = [40, 25, 10, 5, 3, 0, 0, 0, 0, 5, 5, 0, 0, 0, 0, 5, 0, 2];

    internal static void Run()
    {
        ServiceCollection services = new();
        services.AddOldCalcPoolPersistenceInjections();
        Assert.DoesNotContain(services, descriptor =>
            descriptor.ImplementationType?.DeclaringType == typeof(DiscountRepairStore));
        Assert.Equal(ServiceLifetime.Scoped, Assert.Single(services,
            descriptor => descriptor.ServiceType == typeof(DiscountRepairStore)).Lifetime);

        DiscountRepairItem item = new(0, "131420", 131420, 10, "111", "222", "1405/04/12", 100, null, null, "Skipped", null);
        AbBahaCalculationDetails original = new()
        {
            Consumption = 12, DiscountSum = 100, AbBahaDiscount = 40, FazelabDiscount = 20, HotSeasonFazelabDiscount = 5,
            AbonmanAbDiscount = 10, AbonmanFazelabDiscount = 5, MaliatDiscount = 3, HotSeasonDiscount = 5,
            BoodjeDiscount = 5, JavaniDiscount = 5, AvarezDiscount = 2,
        };
        DiscountRepairItem eligible = DiscountRepairService.MatchCalculation(item, original, 12);
        Assert.Equal("Eligible", eligible.Status);
        Assert.Equal(new DiscountRepairAmounts(40, 25, 10, 5, 3, 5, 5, 5, 2), eligible.Amounts);
        Assert.Equal(93m, eligible.Amounts!.RegionalTotal);
        decimal[] warehouseAmounts = GetWarehouseDiscountItems(eligible.Amounts);
        Assert.Equal(ExpectedWarehouseAmounts.Select(amount => (decimal)amount), warehouseAmounts);
        Assert.Equal(eligible.OriginalTotal, warehouseAmounts.Sum());
        Assert.Equal("DiscountTotalMismatch", DiscountRepairService.MatchCalculation(item, original with { DiscountSum = 99 }, 12).Reason);
        Assert.Equal("ItemizedTotalMismatch", DiscountRepairService.MatchCalculation(item, original with { BoodjeDiscount = 4 }, 12).Reason);
        Assert.Equal("ConsumptionMismatch", DiscountRepairService.MatchCalculation(item, original, 11).Reason);
        Assert.Equal("NoRegionalItems", DiscountRepairService.MatchCalculation(item,
            new AbBahaCalculationDetails { Consumption = 12, DiscountSum = 100, JavaniDiscount = 100 }, 12).Reason);

        DateOnly firstDay = new(2026, 6, 28);
        DateOnly issueDay = new(2026, 7, 3);
        HistoricalTag historical = new() { TagId = 1, CreatedAt = new(2026, 5, 1), DeletedAt = new(2026, 7, 15) };
        HistoricalTag afterIssue = new() { TagId = 2, CreatedAt = new(2026, 7, 15) };
        HistoricalTag deletedBefore = new() { TagId = 3, CreatedAt = new(2026, 5, 1), DeletedAt = new(2026, 6, 1) };
        HistoricalTag changed = new() { TagId = 4, CreatedAt = new(2026, 6, 30) };
        Assert.Equal(1, Assert.Single(DiscountRepairService.GetHistoricalTags([historical, afterIssue, deletedBefore], firstDay, issueDay)!));
        Assert.Null(DiscountRepairService.GetHistoricalTags([changed], firstDay, issueDay));
        Console.WriteLine("PASS: discount repair exact totals, regional mapping, consumption and historical tags.");
    }

    internal static async Task RunSqlAsync(string sandboxDatabase)
    {
        await using SqlConnection connection = new(sandboxDatabase);
        await connection.OpenAsync();
        await connection.ExecuteAsync("CREATE DATABASE [131427];");
        string[] discountColumns = Enumerable.Range(1, 18).Select(number => $"ItemOff{number}").ToArray();
        string discountDefinitions = string.Join(", ", discountColumns.Select(column => $"{column} bigint NULL"));
        string discountValues = string.Join(", ", discountColumns.Select((column, index) => $"({index + 1}, w.{column})"));
        await connection.ExecuteAsync($"""
            CREATE TABLE CustomerWarehouse.dbo.Bills (
                Id bigint NOT NULL PRIMARY KEY, ZoneId int, CustomerNumber int, BillId varchar(15), PayId varchar(15),
                RegisterDay char(10), TypeCode int, OldDbDel bit, SumItems bigint, Payable bigint, {discountDefinitions}
            );
            INSERT CustomerWarehouse.dbo.Bills (Id, ZoneId, CustomerNumber, BillId, PayId, RegisterDay, TypeCode, OldDbDel, SumItems, Payable, ItemOff1)
            VALUES (1, 131427, 1, '111', '222', '1405/04/12', 1, 0, 900, 1100, 0),
                   (2, 131427, 1, '111', '222', '1405/04/12', 5, 0, 900, 1100, 72),
                   (3, 131427, 1, '111', '222', '1405/04/13', 1, 0, 900, 1100, 73);
            UPDATE CustomerWarehouse.dbo.Bills SET ItemOff16 = 5 WHERE Id = 1;
            """);
        await connection.ExecuteAsync("""
            CREATE TABLE [131427].dbo.bed_bes (
                town int, radif int, sh_ghabs1 varchar(15), sh_pard1 varchar(15), date_bed char(10), kasr_ha decimal(18,2),
                pri_date char(10), today_date char(10), pri_no int, today_no int, cod_vas int, masraf decimal(18,2),
                cod_enshab int, noe_va int, operator int, del bit, baha decimal(18,2)
            );
            CREATE TABLE [131427].dbo.kasr_ha (
                town int, radif int, sh_ghabs varchar(15), sh_pard varchar(15), date_bed char(10), baha decimal(18,2),
                Id_bedbes int NOT NULL DEFAULT 0, ab_baha decimal(18,2) DEFAULT 0, fas_baha decimal(18,2) DEFAULT 0,
                bodjeh decimal(18,2) DEFAULT 0, shahrdari decimal(18,2) DEFAULT 0, abon_ab decimal(18,2) DEFAULT 0,
                abon_fas decimal(18,2) DEFAULT 0, ab_10 decimal(18,2) DEFAULT 0, zaribfasl decimal(18,2) DEFAULT 0,
                TAB_ABN_A decimal(18,2) DEFAULT 0, TAB_ABN_F decimal(18,2) DEFAULT 0
            );
            INSERT [131427].dbo.bed_bes
            SELECT 131427, n, '111', '222', '1405/04/12', 100, '1405/01/01', '1405/04/09', 17, 29, 1, 12, 1, 1,
                   CASE WHEN n = 5 THEN 665 ELSE 666 END, 0, 900
            FROM (VALUES (1), (2), (3), (3), (4), (5), (6)) v(n);
            INSERT [131427].dbo.kasr_ha (town, radif, sh_ghabs, sh_pard, date_bed, baha)
            SELECT 131427, n, '111', '222', '1405/04/12', CASE WHEN n = 6 THEN 99 ELSE 100 END
            FROM (VALUES (1), (2), (3), (4), (4), (5), (6)) v(n);
            UPDATE [131427].dbo.kasr_ha SET ab_baha = 12, fas_baha = -12 WHERE radif = 2;
            """);

        CancellationToken token = CancellationToken.None;
        DiscountRepairRun run = new(Guid.NewGuid(), Guid.NewGuid(), "1405/04/01", "1405/04/30", 131427, "Pending");
        await CreateRun(connection, run, token);
        Assert.Equal(0, await Approve(connection, run.Id, run.RequestedBy, token));
        Assert.Equal(run, await GetRun(connection, run.Id, token));

        const string databaseName = "131427";
        IConfiguration configuration = new ConfigurationBuilder().AddInMemoryCollection(
            new Dictionary<string, string?> { ["ConnectionStrings:ReportConnection"] = sandboxDatabase }).Build();
        DiscountRepairService repair = new(new DiscountRepairStore(configuration), null!, NullLogger<DiscountRepairService>.Instance);
        Candidate[] candidates = (await GetCandidates(connection, databaseName, run, null, null, token)).OrderBy(c => c.CustomerNumber).ToArray();
        Assert.Equal(new[] { 1, 3, 4 }, candidates.Select(c => c.CustomerNumber));
        Assert.True(candidates[0].IsUnique);
        Assert.False(candidates[1].IsUnique);
        Assert.False(candidates[2].IsUnique);

        DiscountRepairAmounts amounts = new(40, 25, 10, 5, 3, 5, 5, 5, 2);
        DiscountRepairItem approvedPreview = new(0, databaseName, 131427, 1, "111", "222", "1405/04/12", 100, 100,
            amounts, "Eligible", null);
        await SaveScan(connection, run.Id, databaseName, null, [approvedPreview], token);
        await SetStatus(connection, run.Id, "Ready", token);
        Assert.Equal(0, await Approve(connection, run.Id, Guid.NewGuid(), token));
        Assert.Equal(1, await Approve(connection, run.Id, run.RequestedBy, token));

        DiscountRepairItem item = Assert.Single(await GetItems(connection, run.Id, 0, 100, databaseName, true, token)).ToDto();
        Assert.Equal(approvedPreview with { Id = item.Id }, item);
        await CreateBackup(connection, run.Id, databaseName, token);
        string backup = $"[131427].dbo.[KasrHaRepairBackup_{run.Id:N}]";
        Assert.Equal(item.Id, await connection.QuerySingleAsync<long>($"SELECT ItemId FROM {backup};"));
        await using (SqlTransaction transaction = (SqlTransaction)await connection.BeginTransactionAsync(IsolationLevel.Serializable))
        {
            Assert.Single(await GetCandidates(connection, databaseName, run, item, transaction, token));
            Assert.False(await WriteAmounts(connection, run.Id, item, amounts with { AbBaha = 40.001m }, transaction, token));
            await transaction.RollbackAsync();
        }
        await connection.ExecuteAsync("UPDATE [131427].dbo.kasr_ha SET TAB_ABN_A = NULL WHERE radif = 1;");
        await CreateBackup(connection, run.Id, databaseName, token);
        await using (SqlTransaction transaction = (SqlTransaction)await connection.BeginTransactionAsync(IsolationLevel.Serializable))
        {
            Assert.False(await WriteAmounts(connection, run.Id, item, amounts, transaction, token));
            await transaction.RollbackAsync();
        }
        await connection.ExecuteAsync("UPDATE [131427].dbo.kasr_ha SET TAB_ABN_A = 0 WHERE radif = 1;");
        await using (SqlTransaction transaction = (SqlTransaction)await connection.BeginTransactionAsync(IsolationLevel.Serializable))
        {
            Assert.True(await WriteAmounts(connection, run.Id, item, amounts, transaction, token));
            Assert.True(await WriteWarehouseAmounts(connection, item, 900, amounts, transaction, token));
            await SetItemStatus(connection, item.Id, "Applied", null, transaction, token);
            await transaction.RollbackAsync();
        }
        Assert.Equal(0m, await connection.QuerySingleAsync<decimal>(
            "SELECT ab_baha FROM [131427].dbo.kasr_ha WHERE radif = 1;"));
        Assert.Equal(item, Assert.Single(await GetItems(connection, run.Id, 0, 100, databaseName, true, token)).ToDto());
        Assert.Equal(0L, await connection.QuerySingleAsync<long>("SELECT ItemOff1 FROM CustomerWarehouse.dbo.Bills WHERE Id = 1;"));
        Assert.Equal(0, await connection.QuerySingleAsync<int>("SELECT COUNT(*) FROM Atlas.dbo.DiscountRepairWarehouseBackup;"));

        await connection.ExecuteAsync("""
            INSERT CustomerWarehouse.dbo.Bills (Id, ZoneId, CustomerNumber, BillId, PayId, RegisterDay, TypeCode, OldDbDel, SumItems, Payable)
            VALUES (4, 131427, 1, '111', '222', '1405/04/12', 1, 0, 901, 1100);
            """);
        await using (SqlTransaction transaction = (SqlTransaction)await connection.BeginTransactionAsync(IsolationLevel.Serializable))
        {
            Assert.True(await WriteAmounts(connection, run.Id, item, amounts, transaction, token));
            Assert.False(await WriteWarehouseAmounts(connection, item, 900, amounts, transaction, token));
            await transaction.RollbackAsync();
        }
        Assert.Equal(0m, await connection.QuerySingleAsync<decimal>(
            "SELECT ab_baha FROM [131427].dbo.kasr_ha WHERE radif = 1;"));
        await connection.ExecuteAsync("DELETE CustomerWarehouse.dbo.Bills WHERE Id = 4;");

        await using (SqlTransaction transaction = (SqlTransaction)await connection.BeginTransactionAsync(IsolationLevel.Serializable))
        {
            Assert.Single(await GetCandidates(connection, databaseName, run, item, transaction, token));
            Assert.True(await WriteAmounts(connection, run.Id, item, amounts, transaction, token));
            await SetItemStatus(connection, item.Id, "Applied", null, transaction, token);
            await transaction.CommitAsync();
        }
        // A run approved before the warehouse change is eligible for a warehouse-only retry.
        await SetStatus(connection, run.Id, "Applied", token);
        Assert.Equal(1, await Approve(connection, run.Id, run.RequestedBy, token));
        Assert.Equal("Applied", Assert.Single(await GetItems(connection, run.Id, 0, 100, databaseName, true, token)).Status);
        Assert.Empty(await GetCandidates(connection, databaseName, run, item, null, token));
        decimal[] amountsAfter = (await connection.QueryAsync<decimal>("""
            SELECT v.amount FROM [131427].dbo.kasr_ha k
            JOIN [131427].dbo.bed_bes b ON b.town = k.town AND b.radif = k.radif
            CROSS APPLY (VALUES (1, k.baha), (2, k.ab_baha), (3, k.fas_baha), (4, b.kasr_ha), (5, k.Id_bedbes), (6, b.baha)) v(id, amount)
            WHERE k.radif = 1 ORDER BY v.id;
            """)).ToArray();
        Assert.Equal(new decimal[] { 100, 40, 25, 100, 0, 900 }, amountsAfter);
        await connection.ExecuteAsync("UPDATE CustomerWarehouse.dbo.Bills SET ItemOff9 = 99 WHERE Id = 1;");
        await repair.Apply(run.Id, token);
        Assert.Equal("ApplyIncomplete", (await GetRun(connection, run.Id, token))?.Status);
        Assert.Equal("WarehouseBillConflict", Assert.Single(await GetItems(connection, run.Id, 0, 100, databaseName, true, token)).Reason);
        await connection.ExecuteAsync("UPDATE CustomerWarehouse.dbo.Bills SET ItemOff9 = NULL WHERE Id = 1;");
        Assert.Equal(1, await Approve(connection, run.Id, run.RequestedBy, token));
        await repair.Apply(run.Id, token);
        Assert.Empty(await GetItems(connection, run.Id, 0, 100, databaseName, true, token));
        Assert.Equal("Applied", (await GetRun(connection, run.Id, token))?.Status);
        Assert.Equal(0, await Approve(connection, run.Id, run.RequestedBy, token));
        IEnumerable<long> warehouseAmounts = await connection.QueryAsync<long>($"""
            SELECT d.Amount FROM CustomerWarehouse.dbo.Bills w
            CROSS APPLY (VALUES {discountValues}) d(Item, Amount)
            WHERE w.Id = 1 ORDER BY d.Item;
            """);
        Assert.Equal(ExpectedWarehouseAmounts, warehouseAmounts);
        Assert.Equal((900L, 1100L), await connection.QuerySingleAsync<(long SumItems, long Payable)>(
            "SELECT SumItems, Payable FROM CustomerWarehouse.dbo.Bills WHERE Id = 1;"));
        Assert.Equal(new long[] { 72, 73 }, await connection.QueryAsync<long>(
            "SELECT ItemOff1 FROM CustomerWarehouse.dbo.Bills WHERE Id IN (2, 3) ORDER BY Id;"));
        await CreateBackup(connection, run.Id, databaseName, token);
        Assert.Equal(0m, await connection.QuerySingleAsync<decimal>($"SELECT ab_baha FROM {backup};"));

        Assert.Single(await GetItems(connection, run.Id, 0, 100, databaseName, false, token, forRestore: true));
        await connection.ExecuteAsync("UPDATE [131427].dbo.kasr_ha SET ab_baha = 41 WHERE radif = 1;");
        await using (SqlTransaction transaction = (SqlTransaction)await connection.BeginTransactionAsync(IsolationLevel.Serializable))
        {
            Assert.True(await HasBackup(connection, run.Id, databaseName, transaction, token));
            Assert.False(await RestoreAmounts(connection, run.Id, item, amounts, transaction, token));
            await transaction.RollbackAsync();
        }
        Assert.Equal(41m, await connection.QuerySingleAsync<decimal>("SELECT ab_baha FROM [131427].dbo.kasr_ha WHERE radif = 1;"));

        await connection.ExecuteAsync("UPDATE [131427].dbo.kasr_ha SET ab_baha = 40 WHERE radif = 1;");
        await connection.ExecuteAsync("UPDATE CustomerWarehouse.dbo.Bills SET ItemOff18 = 4 WHERE Id = 1;");
        await using (SqlTransaction transaction = (SqlTransaction)await connection.BeginTransactionAsync(IsolationLevel.Serializable))
        {
            Assert.True(await RestoreAmounts(connection, run.Id, item, amounts, transaction, token));
            Assert.False(await RestoreWarehouseAmounts(connection, item, amounts, transaction, token));
            await transaction.RollbackAsync();
        }
        Assert.Equal(40m, await connection.QuerySingleAsync<decimal>("SELECT ab_baha FROM [131427].dbo.kasr_ha WHERE radif = 1;"));
        await connection.ExecuteAsync("UPDATE CustomerWarehouse.dbo.Bills SET ItemOff18 = 2 WHERE Id = 1;");
        await repair.Restore(run.Id, databaseName, token);
        Assert.Equal("Restored", (await GetRun(connection, run.Id, token))?.Status);
        Assert.Empty(await GetItems(connection, run.Id, 0, 100, databaseName, false, token, forRestore: true));
        Assert.Single(await GetCandidates(connection, databaseName, run, item, null, token));
        Assert.Equal(0L, await connection.QuerySingleAsync<long>("SELECT ItemOff1 FROM CustomerWarehouse.dbo.Bills WHERE Id = 1;"));
        Assert.Equal(5L, await connection.QuerySingleAsync<long>("SELECT ItemOff16 FROM CustomerWarehouse.dbo.Bills WHERE Id = 1;"));
        Assert.Null(await connection.QuerySingleAsync<long?>("SELECT ItemOff18 FROM CustomerWarehouse.dbo.Bills WHERE Id = 1;"));
        Console.WriteLine("PASS: SQL discount repair updates and restores regional and warehouse rows together, with legacy retry and conflict checks.");
    }
}
