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
            WHERE c.BillId IN (i.BillId, i.PaddedBillId)
              AND c.ToDayJalali IS NULL
        )
        OPTION (RECOMPILE);
        DROP TABLE #ReceiptInput;
        """;

    private const string CheckCities = """
        SELECT DISTINCT TRY_CONVERT(int, C3)
        FROM [Db70].dbo.T52
        WHERE TRY_CONVERT(int, C3) IN @cityCodes;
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
        foreach (BankReceiptRow[] batch in rows.Chunk(1000))
        {
            batchNumber++;
            Stopwatch timer = Stopwatch.StartNew();
            try
            {
                string payload = JsonSerializer.Serialize(batch.Select(row => new { row.LineNumber, row.BillId }));
                IEnumerable<int> found = await BankReceiptTimeout.RunAsync(
                    $"CustomerWarehouse.dbo.Clients / شناسایی مشترک فعال (بسته {batchNumber}، {batch.Length} رکورد)",
                    () => connection.QueryAsync<int>(new CommandDefinition(CheckSubscribers, new { payments = payload }, commandTimeout: 30, cancellationToken: cancellationToken)));
                HashSet<int> knownLines = found.ToHashSet();
                BankReceiptRow[] missing = batch.Where(row => !knownLines.Contains(row.LineNumber)).ToArray();
                // The current warehouse row is authoritative. Consult T52 only to classify missing IDs.
                Dictionary<int, int?> missingCities = missing.ToDictionary(row => row.LineNumber, row => GetCityCode(row.BillId));
                int[] cityCodes = missingCities.Values.Where(code => code.HasValue).Select(code => code!.Value).Distinct().ToArray();
                HashSet<int> localCities = new();
                if (cityCodes.Length > 0)
                {
                    IEnumerable<int> cities = await BankReceiptTimeout.RunAsync(
                        $"Db70.dbo.T52 / تشخیص شهر شناسه‌های یافت‌نشده (بسته {batchNumber}، {cityCodes.Length} کد شهر)",
                        () => connection.QueryAsync<int>(new CommandDefinition(CheckCities,
                            new { cityCodes }, commandTimeout: 30, cancellationToken: cancellationToken)));
                    localCities.UnionWith(cities);
                }
                foreach (BankReceiptRow row in batch)
                {
                    bool known = knownLines.Contains(row.LineNumber);
                    bool local = !known && missingCities[row.LineNumber] is int cityCode && localCities.Contains(cityCode);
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

    private static int? GetCityCode(string billId) => billId.Length >= 5 && int.TryParse(billId.AsSpan(billId.Length - 5, 3), out int code)
        ? code : null;

    internal static BankReceiptMatch Match(bool localCity, bool knownSubscriber) =>
        knownSubscriber ? new(null, null, []) : localCity ? Issue("UnknownBillId") : Issue("OutsideIsfahan");

    private static BankReceiptMatch Issue(string code) => new(null, null, [new BankReceiptIssue(code, string.Empty)]);
}
