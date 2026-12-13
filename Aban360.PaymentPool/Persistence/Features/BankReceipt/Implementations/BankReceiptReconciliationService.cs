using System.Data;
using System.Text.Json;
using Aban360.Common.Db.Dapper;
using Aban360.PaymentPool.Application.Features.BankReceipt.Contracts;
using Aban360.PaymentPool.Domain.Features.BankReceipt.Entities;
using Dapper;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.Configuration;

namespace Aban360.PaymentPool.Persistence.Features.BankReceipt.Implementations
{
    internal sealed class BankReceiptReconciliationService(IConfiguration configuration)
        : AbstractBaseConnection(configuration), IBankReceiptReconciliationService
    {
        private const string ReadPayments = """
            WITH input AS (
                SELECT LineNumber, BillId, PaymentId, Amount,
                    RIGHT(REPLICATE('0', 13) + BillId, 13) PaddedBillId,
                    RIGHT(REPLICATE('0', 13) + PaymentId, 13) PaddedPaymentId
                FROM OPENJSON(@payments) WITH (
                    LineNumber int, BillId nvarchar(13), PaymentId nvarchar(13), Amount bigint
                )
            )
            """;

        private const string CheckReferences = ReadPayments + """

            SELECT i.LineNumber,
                CAST(CASE WHEN EXISTS (
                    SELECT 1 FROM [Db70].dbo.T52 z
                    WHERE TRY_CONVERT(int, z.C3) = TRY_CONVERT(int, SUBSTRING(i.BillId, LEN(i.BillId)-4, 3))
                ) THEN 1 ELSE 0 END AS bit) AS LocalCity,
                CAST(CASE WHEN EXISTS (
                    SELECT 1 FROM [CustomerWarehouse].dbo.Clients c
                    INNER JOIN [Db70].dbo.T52 z ON z.C1 = c.ZoneId AND c.CustomerNumber BETWEEN z.C9 AND z.C10
                    WHERE c.BillId COLLATE DATABASE_DEFAULT IN (i.BillId, i.PaddedBillId)
                      AND TRY_CONVERT(int, z.C3) = TRY_CONVERT(int, SUBSTRING(i.BillId, LEN(i.BillId)-4, 3))
                ) THEN 1 ELSE 0 END AS bit) AS KnownSubscriber,
                CAST(CASE WHEN EXISTS (
                    SELECT 1 FROM [CustomerWarehouse].dbo.Payments p
                    WHERE p.BillId COLLATE DATABASE_DEFAULT IN (i.BillId, i.PaddedBillId)
                      AND p.PayId COLLATE DATABASE_DEFAULT IN (i.PaymentId, i.PaddedPaymentId)
                    UNION ALL
                    SELECT 1 FROM [CustomerWarehouse].dbo.PaymentsEn p
                    WHERE p.BillId COLLATE DATABASE_DEFAULT IN (i.BillId, i.PaddedBillId)
                      AND p.PayId COLLATE DATABASE_DEFAULT IN (i.PaymentId, i.PaddedPaymentId)
                ) THEN 1 ELSE 0 END AS bit) AS AlreadyPaid
            FROM input i;
            """;

        private const string FindInstallments = ReadPayments + """

            SELECT i.LineNumber, m.InvoiceId, m.Id AS InstallmentId
            FROM input i
            CROSS APPLY (
                SELECT TOP (2) s.InvoiceId, s.Id
                FROM [CalculationPool].[InvoiceInstallment] s
                INNER JOIN [CalculationPool].[Invoice] invoice ON invoice.Id = s.InvoiceId
                WHERE s.BillId IN (i.BillId, i.PaddedBillId)
                  AND s.PaymentId IN (i.PaymentId, i.PaddedPaymentId)
                  AND s.Amount = i.Amount
            ) m;
            """;

        public async Task<IReadOnlyDictionary<int, BankReceiptMatch>> Reconcile(
            IReadOnlyCollection<BankReceiptRow> rows, CancellationToken cancellationToken)
        {
            Dictionary<int, BankReceiptMatch> matches = new(rows.Count);
            if (rows.Count == 0)
                return matches;

            await using SqlConnection reportConnection = _sqlReportConnection;
            await using SqlConnection invoiceConnection = _sqlConnection;
            await reportConnection.OpenAsync(cancellationToken);

            foreach (BankReceiptRow[] batch in rows.Chunk(1000))
            {
                IEnumerable<ReferenceResult> references = await reportConnection.QueryAsync<ReferenceResult>(
                    CreateCommand(CheckReferences, batch, cancellationToken));
                Dictionary<int, ReferenceResult> byLine = references.ToDictionary(row => row.LineNumber);
                BankReceiptRow[] eligible = batch.Where(row => byLine[row.LineNumber] is
                    { LocalCity: true, KnownSubscriber: true, AlreadyPaid: false }).ToArray();

                ILookup<int, InstallmentResult>? installments = null;
                if (eligible.Length > 0)
                {
                    if (invoiceConnection.State == ConnectionState.Closed)
                        await invoiceConnection.OpenAsync(cancellationToken);
                    IEnumerable<InstallmentResult> records = await invoiceConnection.QueryAsync<InstallmentResult>(
                        CreateCommand(FindInstallments, eligible, cancellationToken));
                    installments = records.ToLookup(record => record.LineNumber);
                }

                foreach (BankReceiptRow row in batch)
                {
                    ReferenceResult reference = byLine[row.LineNumber];
                    matches.Add(row.LineNumber, Match(reference.LocalCity, reference.KnownSubscriber,
                        reference.AlreadyPaid, installments?[row.LineNumber] ?? Enumerable.Empty<InstallmentResult>()));
                }
            }

            return matches;
        }

        internal static BankReceiptMatch Match(bool localCity, bool knownSubscriber, bool alreadyPaid,
            IEnumerable<InstallmentResult> installments)
        {
            if (!localCity)
                return Issue("OutsideIsfahan");
            if (!knownSubscriber)
                return Issue("UnknownBillId");
            if (alreadyPaid)
                return Issue("HistoricalDuplicate");

            InstallmentResult[] candidates = installments.Take(2).ToArray();
            return candidates.Length switch
            {
                0 => Issue("InvoiceMismatch"),
                1 => new BankReceiptMatch(candidates[0].InvoiceId, candidates[0].InstallmentId, []),
                _ => Issue("AmbiguousInstallment")
            };
        }

        private static BankReceiptMatch Issue(string code) => new(null, null, [new BankReceiptIssue(code, string.Empty)]);

        private static CommandDefinition CreateCommand(string sql, BankReceiptRow[] rows, CancellationToken token)
        {
            string payload = JsonSerializer.Serialize(rows.Select(row => new { row.LineNumber, row.BillId, row.PaymentId, row.Amount }));
            return new CommandDefinition(sql, new { payments = payload }, commandTimeout: 120, cancellationToken: token);
        }

        private sealed record ReferenceResult(int LineNumber, bool LocalCity, bool KnownSubscriber, bool AlreadyPaid);
        internal sealed record InstallmentResult(int LineNumber, long InvoiceId, long InstallmentId);
    }
}
