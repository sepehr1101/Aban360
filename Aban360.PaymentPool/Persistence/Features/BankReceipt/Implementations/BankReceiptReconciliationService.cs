using System.Diagnostics;
using System.Text.Json;
using Aban360.Common.Db.Dapper;
using Aban360.PaymentPool.Application.Features.BankReceipt.Contracts;
using Aban360.PaymentPool.Application.Features.BankReceipt.Implementations;
using Aban360.PaymentPool.Domain.Features.BankReceipt.Entities;
using Dapper;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;

namespace Aban360.PaymentPool.Persistence.Features.BankReceipt.Implementations;

internal sealed class BankReceiptReconciliationService(IConfiguration configuration,
    ILogger<BankReceiptReconciliationService>? logger = null)
    : AbstractBaseConnection(configuration), IBankReceiptReconciliationService
{
    // Copy the real BillId SQL type and collation, without reading any subscriber rows.
    // This avoids implicit conversion of the indexed Clients column (including varchar databases).
    internal const string CheckSubscribers = """
        SELECT TOP (0) CAST(0 AS int) AS LineNumber, c.BillId, c.BillId AS PaddedBillId
        INTO #ReceiptInput
        FROM dbo.Clients c;

        INSERT INTO #ReceiptInput (LineNumber, BillId, PaddedBillId)
        SELECT LineNumber, BillId, RIGHT(REPLICATE('0', 13) + BillId, 13)
        FROM OPENJSON(@payments) WITH (LineNumber int, BillId nvarchar(13));

        SELECT i.LineNumber
        FROM #ReceiptInput i
        WHERE EXISTS (
            SELECT 1 FROM dbo.Clients c
            WHERE c.BillId = i.BillId
              AND c.ToDayJalali IS NULL
        )
        UNION
        SELECT i.LineNumber
        FROM #ReceiptInput i
        WHERE i.BillId <> i.PaddedBillId
          AND EXISTS (
            SELECT 1 FROM dbo.Clients c
            WHERE c.BillId = i.PaddedBillId
              AND c.ToDayJalali IS NULL
        )
        OPTION (RECOMPILE);
        DROP TABLE #ReceiptInput;
        """;

    private const string CheckCities = """
        SELECT DISTINCT TRY_CONVERT(int, C1) AS ZoneId, TRY_CONVERT(int, C3) AS CityCode
        FROM [Db70].dbo.T52
        WHERE TRY_CONVERT(int, C3) IS NOT NULL;
        """;

    public async Task<IReadOnlyDictionary<int, BankReceiptMatch>> Reconcile(
        IReadOnlyCollection<BankReceiptRow> rows, CancellationToken cancellationToken)
    {
        Dictionary<int, BankReceiptMatch> matches = new(rows.Count);
        if (rows.Count == 0) return matches;

        await using SqlConnection connection = _sqlReportConnection;
        SqlConnectionStringBuilder builder = new(connection.ConnectionString) { InitialCatalog = "CustomerWarehouse" };
        connection.ConnectionString = builder.ConnectionString;
        await BankReceiptTimeout.RunAsync("CustomerWarehouse / برقراری اتصال", () => connection.OpenAsync(cancellationToken));
        int batchNumber = 0;
        ZoneCityLookup? zoneCities = null;
        foreach (BankReceiptRow[] batch in rows.Chunk(1000))
        {
            batchNumber++;
            Stopwatch timer = Stopwatch.StartNew();
            try
            {
                // Only a structurally valid tanker water payment with a matching zone/city pair bypasses Clients.
                if (zoneCities == null && batch.Any(row => row.TransactionTypeCode == 1 && BankReceiptTankerBillId.TryGetRoute(row.BillId, out _)))
                    zoneCities = await ReadZoneCities(connection, batchNumber, cancellationToken);

                List<BankReceiptRow> subscribers = new(batch.Length);
                foreach (BankReceiptRow row in batch)
                {
                    if (zoneCities != null && BankReceiptTankerBillId.IsValid(row, zoneCities.TankerRoutes))
                        matches.Add(row.LineNumber, Match(true, true));
                    else
                        subscribers.Add(row);
                }
                if (subscribers.Count == 0) continue;

                string payload = JsonSerializer.Serialize(subscribers.Select(row => new { row.LineNumber, row.BillId }));
                IEnumerable<int> found = await BankReceiptTimeout.RunAsync(
                    $"CustomerWarehouse.dbo.Clients / شناسایی مشترک فعال (بسته {batchNumber}، {subscribers.Count} رکورد)",
                    () => connection.QueryAsync<int>(new CommandDefinition(CheckSubscribers, new { payments = payload }, commandTimeout: BankReceiptTimeout.CommandTimeoutSeconds, cancellationToken: cancellationToken)));
                HashSet<int> knownLines = found.ToHashSet();
                BankReceiptRow[] missing = subscribers.Where(row => !knownLines.Contains(row.LineNumber)).ToArray();
                // The current warehouse row is authoritative. Consult T52 only to classify missing IDs.
                Dictionary<int, int?> missingCities = missing.ToDictionary(row => row.LineNumber, row => GetCityCode(row.BillId));
                if (zoneCities == null && missingCities.Values.Any(code => code.HasValue))
                    zoneCities = await ReadZoneCities(connection, batchNumber, cancellationToken);
                foreach (BankReceiptRow row in subscribers)
                {
                    bool known = knownLines.Contains(row.LineNumber);
                    bool local = !known && missingCities[row.LineNumber] is int cityCode && zoneCities?.Cities.Contains(cityCode) == true;
                    matches.Add(row.LineNumber, Match(local, known));
                }
            }
            finally
            {
                logger?.LogInformation("Bank receipt subscriber matching: {Count} rows in {ElapsedMs} ms", batch.Length, timer.ElapsedMilliseconds);
            }
        }
        return matches;
    }

    private static async Task<ZoneCityLookup> ReadZoneCities(SqlConnection connection, int batchNumber, CancellationToken cancellationToken)
    {
        IEnumerable<ZoneCity> mappings = await BankReceiptTimeout.RunAsync(
            $"Db70.dbo.T52 / خواندن یک‌باره کد ناحیه و شهر (بسته {batchNumber})",
            () => connection.QueryAsync<ZoneCity>(new CommandDefinition(CheckCities,
                commandTimeout: BankReceiptTimeout.CommandTimeoutSeconds, cancellationToken: cancellationToken)));
        ZoneCityLookup lookup = new();
        foreach (ZoneCity mapping in mappings)
        {
            lookup.Cities.Add(mapping.CityCode);
            if (mapping.ZoneId is >= 100000 and <= 999999 && mapping.CityCode is > 0 and <= 999)
                lookup.TankerRoutes.Add((mapping.ZoneId.Value % 10000, mapping.CityCode));
        }
        return lookup;
    }

    private sealed class ZoneCity
    {
        public int? ZoneId { get; set; }
        public int CityCode { get; set; }
    }

    private sealed class ZoneCityLookup
    {
        public HashSet<int> Cities { get; } = new();
        public HashSet<(int ZoneSuffix, int CityCode)> TankerRoutes { get; } = new();
    }

    private static int? GetCityCode(string billId) => billId.Length >= 5 && int.TryParse(billId.AsSpan(billId.Length - 5, 3), out int code)
        ? code : null;

    internal static BankReceiptMatch Match(bool localCity, bool knownSubscriber) =>
        knownSubscriber ? new(null, null, []) : localCity ? Issue("UnknownBillId") : Issue("OutsideIsfahan");

    private static BankReceiptMatch Issue(string code) => new(null, null, [new BankReceiptIssue(code, string.Empty)]);
}
