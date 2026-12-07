using System.Data;
using System.Text.Json;
using Aban360.Common.Db.Dapper;
using Aban360.OldCalcPool.Domain.Features.Processing.Dto.Commands;
using Aban360.OldCalcPool.Domain.Features.Processing.Dto.Queries.Input;
using Dapper;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.Configuration;

namespace Aban360.OldCalcPool.Persistence.Features.Processing.Queries.Implementations;

internal sealed partial class DiscountRepairStore(IConfiguration configuration) : AbstractBaseConnection(configuration)
{
    internal sealed record Candidate(int ZoneId, int CustomerNumber, string BillId, string PaymentId, string RegisterDate,
        decimal OriginalTotal, string? PreviousDate, string? CurrentDate, int? PreviousNumber, int? CurrentNumber,
        int? CounterStateCode, decimal? Consumption, decimal? BilledAmount, int? UsageId, int? BranchType, bool IsUnique);

    internal sealed record HistoricalReading : CustomerDetailInfoInputDto
    {
        public DateTime InsertDateTime { get; set; }
        public double DiscountSum { get; set; }
        public double SumItems { get; set; }
        public double Consumption { get; set; }
    }
    internal sealed class HistoricalTag
    {
        public int TagId { get; set; }
        public DateTime? CreatedAt { get; set; }
        public DateTime? DeletedAt { get; set; }
        public string? Expiry { get; set; }
    }

    internal sealed class ItemRow
    {
        public long Id { get; set; }
        public string DatabaseName { get; set; } = null!;
        public int ZoneId { get; set; }
        public int CustomerNumber { get; set; }
        public string BillId { get; set; } = null!;
        public string PaymentId { get; set; } = null!;
        public string RegisterDate { get; set; } = null!;
        public decimal OriginalTotal { get; set; }
        public decimal? CalculatedTotal { get; set; }
        public string? AmountsJson { get; set; }
        public string Status { get; set; } = null!;
        public string? Reason { get; set; }

        public DiscountRepairItem ToDto() => new(Id, DatabaseName, ZoneId, CustomerNumber, BillId, PaymentId, RegisterDate,
            OriginalTotal, CalculatedTotal, AmountsJson is null ? null : JsonSerializer.Deserialize<DiscountRepairAmounts>(AmountsJson), Status, Reason);
    }

    internal SqlConnection Connection() => _sqlReportConnection;

    internal static Task<int> CreateRun(SqlConnection connection, DiscountRepairRun run, CancellationToken token) =>
        connection.ExecuteAsync(new CommandDefinition("""
            INSERT Atlas.dbo.DiscountRepairRun (Id, RequestedBy, FromDate, ToDate, ZoneId, Status)
            VALUES (@Id, @RequestedBy, @FromDate, @ToDate, @ZoneId, @Status);
            """, run, cancellationToken: token));

    internal static Task<DiscountRepairRun?> GetRun(SqlConnection connection, Guid id, CancellationToken token) =>
        connection.QuerySingleOrDefaultAsync<DiscountRepairRun>(new CommandDefinition("""
            SELECT Id, RequestedBy, FromDate, ToDate, ZoneId, Status
            FROM Atlas.dbo.DiscountRepairRun WHERE Id = @id;
            """, new { id }, cancellationToken: token));

    internal static Task<int> SetStatus(SqlConnection connection, Guid id, string status, CancellationToken token) =>
        connection.ExecuteAsync(new CommandDefinition("""
            UPDATE Atlas.dbo.DiscountRepairRun SET Status = @status WHERE Id = @id;
            """, new { id, status }, cancellationToken: token));

    internal static Task<int> Approve(SqlConnection connection, Guid id, Guid userId, CancellationToken token) =>
        connection.ExecuteAsync(new CommandDefinition("""
            UPDATE Atlas.dbo.DiscountRepairRun
            SET Status = 'Applying', ApprovedAt = COALESCE(ApprovedAt, SYSUTCDATETIME())
            WHERE Id = @id AND RequestedBy = @userId
              AND (Status IN ('Ready', 'Applying', 'ApplyIncomplete') OR (Status = 'Applied' AND EXISTS (
                  SELECT 1 FROM Atlas.dbo.DiscountRepairItem i
                  WHERE i.RunId = @id AND i.Status = 'Applied' AND NOT EXISTS (
                      SELECT 1 FROM Atlas.dbo.DiscountRepairWarehouseBackup s WHERE s.ItemId = i.Id
                  )
              )));
            """, new { id, userId }, cancellationToken: token));

    internal static async Task LockRun(SqlConnection connection, Guid id, CancellationToken token)
    {
        int result = await connection.ExecuteScalarAsync<int>(new CommandDefinition("""
            DECLARE @result int;
            EXEC @result = sys.sp_getapplock @Resource = @resource, @LockMode = 'Exclusive', @LockOwner = 'Session', @LockTimeout = 0;
            SELECT @result;
            """, new { resource = $"DiscountRepair:{id:N}" }, cancellationToken: token));
        if (result < 0)
        {
            throw new InvalidOperationException("The discount repair run is already in progress.");
        }
    }

    internal static Task UnlockRun(SqlConnection connection, Guid id) =>
        connection.ExecuteAsync("EXEC sys.sp_releaseapplock @Resource = @resource, @LockOwner = 'Session';",
            new { resource = $"DiscountRepair:{id:N}" });

    internal async Task<string[]> GetDatabases(SqlConnection connection, int? zoneId, CancellationToken token)
    {
        IEnumerable<int> zones = await connection.QueryAsync<int>(new CommandDefinition("""
            SELECT DISTINCT CONVERT(int, C0) FROM Db70.dbo.T51
            WHERE C0 > 0 AND (@zoneId IS NULL OR C0 = @zoneId);
            """, new { zoneId }, cancellationToken: token));
        return zones.Select(GetDbName).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal).ToArray();
    }

    internal static Task<IEnumerable<DiscountRepairSummary>> Summary(SqlConnection connection, Guid id, CancellationToken token) =>
        connection.QueryAsync<DiscountRepairSummary>(new CommandDefinition("""
            SELECT d.DatabaseName, COALESCE(i.Status, CASE WHEN d.Reason IS NULL THEN 'NoCandidates' ELSE 'ScanError' END) AS Status,
                   COALESCE(i.Reason, d.Reason) AS Reason, COUNT_BIG(i.Id) AS Count
            FROM Atlas.dbo.DiscountRepairDatabase d
            LEFT JOIN Atlas.dbo.DiscountRepairItem i ON i.RunId = d.RunId AND i.DatabaseName = d.DatabaseName
            WHERE d.RunId = @id
            GROUP BY d.DatabaseName, d.Reason, i.Status, i.Reason
            ORDER BY d.DatabaseName, i.Status, i.Reason;
            """, new { id }, cancellationToken: token));

    internal static Task<IEnumerable<ItemRow>> GetItems(SqlConnection connection, Guid id, long after, int take,
        string? database, bool forApply, CancellationToken token, bool forRestore = false) =>
        connection.QueryAsync<ItemRow>(new CommandDefinition("""
            SELECT TOP (@take) i.Id, DatabaseName, ZoneId, CustomerNumber, BillId, PaymentId, RegisterDate,
                   OriginalTotal, CalculatedTotal, AmountsJson, Status, Reason
            FROM Atlas.dbo.DiscountRepairItem i
            WHERE RunId = @id AND Id > @after
              AND (@database IS NULL OR DatabaseName = @database)
              AND (@forApply = 0 OR Status IN ('Eligible', 'ApplyError') OR (Status = 'Applied' AND NOT EXISTS (
                  SELECT 1 FROM Atlas.dbo.DiscountRepairWarehouseBackup s WHERE s.ItemId = i.Id
              )))
              AND (@forRestore = 0 OR Status IN ('Applied', 'RestoreError'))
            ORDER BY Id;
            """, new { id, after, take, database, forApply, forRestore }, cancellationToken: token));

    internal static async Task SaveScan(SqlConnection connection, Guid id, string database, string? reason,
        IReadOnlyCollection<DiscountRepairItem> items, CancellationToken token)
    {
        await using SqlTransaction transaction = (SqlTransaction)await connection.BeginTransactionAsync(token);
        await connection.ExecuteAsync(new CommandDefinition("""
            DELETE Atlas.dbo.DiscountRepairItem WHERE RunId = @id AND DatabaseName = @database;
            DELETE Atlas.dbo.DiscountRepairDatabase WHERE RunId = @id AND DatabaseName = @database;
            INSERT Atlas.dbo.DiscountRepairDatabase (RunId, DatabaseName, Reason) VALUES (@id, @database, @reason);
            """, new { id, database, reason }, transaction, cancellationToken: token));

        foreach (DiscountRepairItem[] batch in items.Chunk(500))
        {
            string json = JsonSerializer.Serialize(batch.Select(item => new
            {
                item.ZoneId, item.CustomerNumber, item.BillId, item.PaymentId, item.RegisterDate, item.OriginalTotal,
                item.CalculatedTotal, AmountsJson = item.Amounts is null ? null : JsonSerializer.Serialize(item.Amounts),
                item.Status, item.Reason,
            }));
            await connection.ExecuteAsync(new CommandDefinition("""
                INSERT Atlas.dbo.DiscountRepairItem (RunId, DatabaseName, ZoneId, CustomerNumber, BillId, PaymentId,
                    RegisterDate, OriginalTotal, CalculatedTotal, AmountsJson, Status, Reason)
                SELECT @id, @database, ZoneId, CustomerNumber, BillId, PaymentId,
                    RegisterDate, OriginalTotal, CalculatedTotal, AmountsJson, Status, Reason
                FROM OPENJSON(@json) WITH (ZoneId int, CustomerNumber int, BillId varchar(30), PaymentId varchar(30),
                    RegisterDate char(10), OriginalTotal decimal(28,12), CalculatedTotal decimal(28,12),
                    AmountsJson nvarchar(500), Status varchar(24), Reason varchar(50));
                """, new { id, database, json }, transaction, cancellationToken: token));
        }
        await transaction.CommitAsync(token);
    }

    internal static Task<int> SetItemStatus(SqlConnection connection, long id, string status, string? reason, SqlTransaction? transaction,
        CancellationToken token) =>
        connection.ExecuteAsync(new CommandDefinition("""
            UPDATE Atlas.dbo.DiscountRepairItem SET Status = @status, Reason = @reason WHERE Id = @id;
            """, new { id, status, reason }, transaction, cancellationToken: token));

    private const string ZeroItems = """
        k.ab_baha = 0 AND k.fas_baha = 0 AND k.abon_ab = 0 AND k.abon_fas = 0 AND k.shahrdari = 0
        AND k.zaribfasl = 0 AND k.bodjeh = 0 AND k.ab_10 = 0
        AND COALESCE(k.TAB_ABN_A, 0) = 0 AND COALESCE(k.TAB_ABN_F, 0) = 0
        """;

    private static string RegionalSchema(string database)
    {
        if (database == "Abfar" || (database.Length is > 0 and <= 10 && database.All(char.IsAsciiDigit)))
        {
            return $"[{database}].dbo";
        }
        throw new ArgumentException("Invalid regional database name.", nameof(database));
    }

    private static string BackupTable(string database, Guid runId) =>
        $"{RegionalSchema(database)}.[KasrHaRepairBackup_{runId:N}]";

    internal static async Task CreateBackup(SqlConnection connection, Guid runId, string database, CancellationToken token)
    {
        string schema = RegionalSchema(database);
        string backup = BackupTable(database, runId);
        await using SqlTransaction transaction = (SqlTransaction)await connection.BeginTransactionAsync(IsolationLevel.Serializable, token);
        string sql = $"""
            IF OBJECT_ID(@backup, 'U') IS NULL
            BEGIN
                SELECT i.Id AS ItemId, k.town, k.radif, k.sh_ghabs, k.sh_pard, k.date_bed, k.baha,
                       k.ab_baha, k.fas_baha, k.abon_ab, k.abon_fas, k.shahrdari, k.zaribfasl, k.bodjeh,
                       k.ab_10, k.TAB_ABN_A, k.TAB_ABN_F
                INTO {backup}
                FROM Atlas.dbo.DiscountRepairItem i
                JOIN {schema}.kasr_ha k ON k.town = i.ZoneId AND k.radif = i.CustomerNumber
                    AND CONVERT(nvarchar(30), k.sh_ghabs) COLLATE DATABASE_DEFAULT = i.BillId COLLATE DATABASE_DEFAULT
                    AND CONVERT(nvarchar(30), k.sh_pard) COLLATE DATABASE_DEFAULT = i.PaymentId COLLATE DATABASE_DEFAULT
                    AND CONVERT(nvarchar(30), k.date_bed) COLLATE DATABASE_DEFAULT = i.RegisterDate COLLATE DATABASE_DEFAULT
                WHERE i.RunId = @runId AND i.DatabaseName = @database
                  AND i.Status IN ('Eligible', 'ApplyError') AND k.baha = i.OriginalTotal AND {ZeroItems}
                  AND 1 = (
                      SELECT COUNT_BIG(*) FROM {schema}.kasr_ha x
                      WHERE x.town = k.town AND x.radif = k.radif AND x.sh_ghabs = k.sh_ghabs
                        AND x.sh_pard = k.sh_pard AND x.date_bed = k.date_bed
                  );
                CREATE UNIQUE CLUSTERED INDEX IX_ItemId ON {backup}(ItemId);
            END;
            """;
        await connection.ExecuteAsync(new CommandDefinition(sql, new { backup, runId, database }, transaction,
            commandTimeout: 120, cancellationToken: token));
        await transaction.CommitAsync(token);
    }

    internal static Task<bool> HasBackup(SqlConnection connection, Guid runId, string database, SqlTransaction transaction,
        CancellationToken token) =>
        connection.ExecuteScalarAsync<bool>(new CommandDefinition("""
            SELECT CONVERT(bit, CASE WHEN OBJECT_ID(@backup, 'U') IS NULL THEN 0 ELSE 1 END);
            """, new { backup = BackupTable(database, runId) }, transaction, cancellationToken: token));

    private const string MatchesBackupKey = """
        s.ItemId = @Id AND s.town = k.town AND s.radif = k.radif AND s.sh_ghabs = k.sh_ghabs
        AND s.sh_pard = k.sh_pard AND s.date_bed = k.date_bed AND s.baha = k.baha
        """;

    internal static Task<IEnumerable<Candidate>> GetCandidates(SqlConnection connection, string database, DiscountRepairRun run,
        DiscountRepairItem? item, SqlTransaction? transaction, CancellationToken token)
    {
        string schema = RegionalSchema(database);
        string itemFilter = item is null ? string.Empty : """
            AND b.town = @itemZone AND b.radif = @customer AND b.sh_ghabs1 = @bill AND b.sh_pard1 = @payment
            AND b.date_bed = @registerDate
            """;
        // DISTINCT collapses duplicate result rows for reporting. The two counts still reject either duplicate source.
        string sql = $"""
            SELECT DISTINCT CONVERT(int, b.town) AS ZoneId, CONVERT(int, b.radif) AS CustomerNumber,
                   RTRIM(b.sh_ghabs1) AS BillId, RTRIM(b.sh_pard1) AS PaymentId, RTRIM(b.date_bed) AS RegisterDate,
                   CONVERT(decimal(28,12), k.baha) AS OriginalTotal, RTRIM(b.pri_date) AS PreviousDate,
                   RTRIM(b.today_date) AS CurrentDate, CONVERT(int, b.pri_no) AS PreviousNumber,
                   CONVERT(int, b.today_no) AS CurrentNumber, CONVERT(int, b.cod_vas) AS CounterStateCode,
                   CONVERT(decimal(28,12), b.masraf) AS Consumption, CONVERT(decimal(28,12), b.baha) AS BilledAmount,
                   CONVERT(int, b.cod_enshab) AS UsageId,
                   CONVERT(int, b.noe_va) AS BranchType,
                   CONVERT(bit, CASE WHEN bills.MatchCount = 1 AND discounts.MatchCount = 1 THEN 1 ELSE 0 END) AS IsUnique
            FROM {schema}.bed_bes b
            INNER JOIN {schema}.kasr_ha k ON k.town = b.town AND k.radif = b.radif AND k.sh_ghabs = b.sh_ghabs1
                 AND k.sh_pard = b.sh_pard1 AND k.date_bed = b.date_bed AND k.baha = b.kasr_ha
            CROSS APPLY (
                SELECT COUNT_BIG(*) AS MatchCount FROM {schema}.bed_bes x
                WHERE x.town = b.town AND x.radif = b.radif AND x.sh_ghabs1 = b.sh_ghabs1
                  AND x.sh_pard1 = b.sh_pard1 AND x.date_bed = b.date_bed
            ) bills
            CROSS APPLY (
                SELECT COUNT_BIG(*) AS MatchCount FROM {schema}.kasr_ha x
                WHERE x.town = k.town AND x.radif = k.radif AND x.sh_ghabs = k.sh_ghabs
                  AND x.sh_pard = k.sh_pard AND x.date_bed = k.date_bed
            ) discounts
            WHERE b.date_bed BETWEEN @FromDate AND @ToDate AND b.operator = 666 AND b.del = 0
              AND (@ZoneId IS NULL OR b.town = @ZoneId) AND k.baha > 0 AND {ZeroItems}
              {itemFilter};
            """;
        return connection.QueryAsync<Candidate>(new CommandDefinition(sql, new
        {
            run.FromDate, run.ToDate, run.ZoneId, itemZone = item?.ZoneId, customer = item?.CustomerNumber,
            bill = item?.BillId, payment = item?.PaymentId, registerDate = item?.RegisterDate,
        }, transaction, commandTimeout: 120, cancellationToken: token));
    }

    internal static Task<IEnumerable<HistoricalReading>> GetReadings(SqlConnection connection, Candidate candidate,
        DateTime registerDay, SqlTransaction? transaction, CancellationToken token) =>
        connection.QueryAsync<HistoricalReading>(new CommandDefinition("""
            SELECT TOP (2) m.ZoneId, m.CustomerNumber AS Radif, m.BranchTypeId AS BranchType, m.UsageId,
                   m.DomesticUnit, m.CommercialUnit AS CommertialUnit, m.OtherUnit, m.EmptyUnit,
                   m.WaterInstallationDateJalali, m.SewageInstallationDateJalali, m.WaterRegisterDate, m.SewageRegisterDate,
                   m.SewageCalcState, m.ContractualCapacity, m.HouseholdNumber, m.HouseholdDate, m.ReadingNumber,
                   m.VillageId, m.IsSpecial, m.VirtualCategoryId, m.InsertDateTime, m.DiscountSum, m.SumItems, m.Consumption
            FROM Atlas.dbo.MeterReadingDetail m
            WHERE m.ZoneId = @ZoneId AND m.CustomerNumber = @CustomerNumber AND m.BillId = @BillId
              AND m.PreviousDateJalali = @PreviousDate AND m.CurrentDateJalali = @CurrentDate
              AND m.PreviousNumber = @PreviousNumber AND m.CurrentNumber = @CurrentNumber
              AND m.CurrentCounterStateCode = @CounterStateCode AND m.UsageId = @UsageId AND m.BranchTypeId = @BranchType
              AND m.InsertDateTime < @endDay AND m.DiscountSum IS NOT NULL AND m.SumItems IS NOT NULL AND m.Consumption IS NOT NULL
              AND m.ExcludedByUserId IS NULL AND m.RemovedByUserId IS NULL AND m.RemovedDateTime IS NULL
              AND EXISTS (
                  SELECT 1 FROM Atlas.dbo.MeterFlow f
                  WHERE f.FirstFlowId = m.FlowImportedId AND f.ZoneId = m.ZoneId AND f.MeterFlowStepId = 5
                    AND f.InsertDateTime >= @registerDay AND f.InsertDateTime < @endDay
                    AND f.InsertDateTime >= m.InsertDateTime AND f.RemovedDateTime IS NULL
              );
            """, new
        {
            candidate.ZoneId, candidate.CustomerNumber, candidate.BillId, candidate.PreviousDate, candidate.CurrentDate,
            candidate.PreviousNumber, candidate.CurrentNumber, candidate.CounterStateCode, candidate.UsageId, candidate.BranchType,
            registerDay, endDay = registerDay.AddDays(1),
        }, transaction, cancellationToken: token));

    internal static Task<IEnumerable<HistoricalTag>> GetTags(SqlConnection connection, string billId, SqlTransaction? transaction, CancellationToken token) =>
        connection.QueryAsync<HistoricalTag>(new CommandDefinition("""
            SELECT TagId, CreateDateTime AS CreatedAt, DeleteDateTime AS DeletedAt, ExpireDateJalali AS Expiry
            FROM CustomerWarehouse.dbo.BillIdTags WHERE BillId = @billId;
            """, new { billId }, transaction, cancellationToken: token));

    internal static async Task<bool> WriteAmounts(SqlConnection connection, Guid runId, DiscountRepairItem item, DiscountRepairAmounts amounts,
        SqlTransaction transaction, CancellationToken token)
    {
        string schema = RegionalSchema(item.DatabaseName);
        string sql = $"""
            UPDATE k SET ab_baha = @AbBaha, fas_baha = @FasBaha, abon_ab = @AbonAb, abon_fas = @AbonFas,
                         shahrdari = @Shahrdari, zaribfasl = @ZaribFasl, bodjeh = @Bodjeh
            FROM {schema}.kasr_ha k
            WHERE k.town = @ZoneId AND k.radif = @CustomerNumber AND k.sh_ghabs = @BillId AND k.sh_pard = @PaymentId
              AND k.date_bed = @RegisterDate AND k.baha = @OriginalTotal AND {ZeroItems}
              AND EXISTS (
                  SELECT 1 FROM {BackupTable(item.DatabaseName, runId)} s
                  WHERE {MatchesBackupKey}
                    AND NOT EXISTS (
                        SELECT k.ab_baha, k.fas_baha, k.abon_ab, k.abon_fas, k.shahrdari, k.zaribfasl, k.bodjeh,
                               k.ab_10, k.TAB_ABN_A, k.TAB_ABN_F
                        EXCEPT
                        SELECT s.ab_baha, s.fas_baha, s.abon_ab, s.abon_fas, s.shahrdari, s.zaribfasl, s.bodjeh,
                               s.ab_10, s.TAB_ABN_A, s.TAB_ABN_F
                    )
              );
            IF @@ROWCOUNT = 1
                SELECT CONVERT(bit, CASE WHEN k.ab_baha = @AbBaha AND k.fas_baha = @FasBaha AND k.abon_ab = @AbonAb
                    AND k.abon_fas = @AbonFas AND k.shahrdari = @Shahrdari AND k.zaribfasl = @ZaribFasl
                    AND k.bodjeh = @Bodjeh AND k.baha = @OriginalTotal THEN 1 ELSE 0 END)
                FROM {schema}.kasr_ha k
                WHERE k.town = @ZoneId AND k.radif = @CustomerNumber AND k.sh_ghabs = @BillId AND k.sh_pard = @PaymentId
                  AND k.date_bed = @RegisterDate;
            ELSE SELECT CONVERT(bit, 0);
            """;

        // Identity, uniqueness and original amount are checked with serializable reads in this same transaction.
        return await connection.QuerySingleAsync<bool>(new CommandDefinition(sql, new
        {
            item.Id, item.ZoneId, item.CustomerNumber, item.BillId, item.PaymentId, item.RegisterDate, item.OriginalTotal,
            amounts.AbBaha, amounts.FasBaha, amounts.AbonAb, amounts.AbonFas, amounts.Shahrdari, amounts.ZaribFasl, amounts.Bodjeh,
        }, transaction, cancellationToken: token));
    }

    private static string AppliedRegionalMatch(string schema) => $"""
            WHERE k.town = @ZoneId AND k.radif = @CustomerNumber AND k.sh_ghabs = @BillId AND k.sh_pard = @PaymentId
              AND k.date_bed = @RegisterDate AND k.baha = @OriginalTotal
              AND k.ab_baha = @AbBaha AND k.fas_baha = @FasBaha AND k.abon_ab = @AbonAb AND k.abon_fas = @AbonFas
              AND k.shahrdari = @Shahrdari AND k.zaribfasl = @ZaribFasl AND k.bodjeh = @Bodjeh
              AND NOT EXISTS (
                  SELECT k.ab_10, k.TAB_ABN_A, k.TAB_ABN_F EXCEPT SELECT s.ab_10, s.TAB_ABN_A, s.TAB_ABN_F
              )
              AND 1 = (
                  SELECT COUNT_BIG(*) FROM {schema}.kasr_ha x WITH (UPDLOCK, HOLDLOCK)
                  WHERE x.town = k.town AND x.radif = k.radif AND x.sh_ghabs = k.sh_ghabs
                    AND x.sh_pard = k.sh_pard AND x.date_bed = k.date_bed
              )
              AND 1 = (
                  SELECT COUNT_BIG(*) FROM {schema}.bed_bes b
                  WHERE b.town = k.town AND b.radif = k.radif AND b.sh_ghabs1 = k.sh_ghabs
                    AND b.sh_pard1 = k.sh_pard AND b.date_bed = k.date_bed
              )
              AND EXISTS (
                  SELECT 1 FROM {schema}.bed_bes b
                  WHERE b.town = k.town AND b.radif = k.radif AND b.sh_ghabs1 = k.sh_ghabs AND b.sh_pard1 = k.sh_pard
                    AND b.date_bed = k.date_bed AND b.del = 0 AND b.operator = 666 AND b.kasr_ha = k.baha
              )
            """;

    internal static Task<decimal?> GetAppliedRegionalBillAmount(SqlConnection connection, Guid runId, DiscountRepairItem item,
        DiscountRepairAmounts amounts, SqlTransaction transaction, CancellationToken token)
    {
        string schema = RegionalSchema(item.DatabaseName);
        string sql = $"""
            SELECT b.baha
            FROM {schema}.kasr_ha k
            JOIN {BackupTable(item.DatabaseName, runId)} s ON {MatchesBackupKey}
            JOIN {schema}.bed_bes b ON b.town = k.town AND b.radif = k.radif AND b.sh_ghabs1 = k.sh_ghabs
                AND b.sh_pard1 = k.sh_pard AND b.date_bed = k.date_bed
            {AppliedRegionalMatch(schema)};
            """;
        return connection.QuerySingleOrDefaultAsync<decimal?>(new CommandDefinition(sql, new
        {
            item.Id, item.ZoneId, item.CustomerNumber, item.BillId, item.PaymentId, item.RegisterDate, item.OriginalTotal,
            amounts.AbBaha, amounts.FasBaha, amounts.AbonAb, amounts.AbonFas, amounts.Shahrdari, amounts.ZaribFasl, amounts.Bodjeh,
        }, transaction, cancellationToken: token));
    }

    internal static Task<bool> RestoreAmounts(SqlConnection connection, Guid runId, DiscountRepairItem item, DiscountRepairAmounts amounts,
        SqlTransaction transaction, CancellationToken token)
    {
        string schema = RegionalSchema(item.DatabaseName);
        string backup = BackupTable(item.DatabaseName, runId);
        string sql = $"""
            UPDATE k SET ab_baha = s.ab_baha, fas_baha = s.fas_baha, abon_ab = s.abon_ab, abon_fas = s.abon_fas,
                         shahrdari = s.shahrdari, zaribfasl = s.zaribfasl, bodjeh = s.bodjeh
            FROM {schema}.kasr_ha k
            JOIN {backup} s ON {MatchesBackupKey}
            {AppliedRegionalMatch(schema)};
            DECLARE @affected int = @@ROWCOUNT;
            SELECT CONVERT(bit, CASE WHEN @affected = 1 AND EXISTS (
                SELECT 1 FROM {schema}.kasr_ha k
                JOIN {backup} s ON {MatchesBackupKey}
                WHERE k.ab_baha = s.ab_baha AND k.fas_baha = s.fas_baha AND k.abon_ab = s.abon_ab
                  AND k.abon_fas = s.abon_fas AND k.shahrdari = s.shahrdari
                  AND k.zaribfasl = s.zaribfasl AND k.bodjeh = s.bodjeh
            ) THEN 1 ELSE 0 END);
            """;
        return connection.ExecuteScalarAsync<bool>(new CommandDefinition(sql, new
        {
            item.Id, item.ZoneId, item.CustomerNumber, item.BillId, item.PaymentId, item.RegisterDate, item.OriginalTotal,
            amounts.AbBaha, amounts.FasBaha, amounts.AbonAb, amounts.AbonFas, amounts.Shahrdari, amounts.ZaribFasl, amounts.Bodjeh,
        }, transaction, cancellationToken: token));
    }
}
