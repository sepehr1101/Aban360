using System.Diagnostics;
using System.Globalization;
using System.Text;
using System.Text.Json;
using Aban360.Common.Extensions;
using Aban360.PaymentPool.Application.Features.BankReceipt.Contracts;
using Aban360.PaymentPool.Application.Features.BankReceipt.Implementations;
using Aban360.PaymentPool.Application.Features.BankReceipt.Services;
using Aban360.PaymentPool.Domain.Features.BankReceipt.Dto;
using Aban360.PaymentPool.Domain.Features.BankReceipt.Entities;
using Xunit;

public sealed class BankReceiptLoadTests
{
    [Theory]
    [InlineData(156, false)]
    [InlineData(945, false)]
    [InlineData(4832, false)]
    [InlineData(10000, false)]
    [InlineData(156, true)]
    public async Task ReconcileLargeFileWithoutInvoiceLookup(int count, bool missingLastSubscriber)
    {
        StringBuilder text = new();
        text.Append("10911814050901").Append((123L*count).ToString("D20", CultureInfo.InvariantCulture))
            .Append(count.ToString("D12", CultureInfo.InvariantCulture)).AppendLine();
        for (int i = 0; i < count; i++)
        {
            string billId = TransactionIdGenerator.GenerateBillId((123456+i).ToString(CultureInfo.InvariantCulture), "091");
            string paymentId = TransactionIdGenerator.GeneratePaymentId(123000,billId,i%2 == 0 ? "100" : "000");
            text.Append("0000015914050901").Append(billId.PadLeft(13,'0'))
                .Append(paymentId.PadLeft(13,'0')).Append((i+1).ToString("D6", CultureInfo.InvariantCulture)).AppendLine();
        }
        Guid user = Guid.NewGuid();
        MemoryRepository repo = new();
        CountingMatcher matcher = new(missingLastSubscriber);
        BankReceiptService service = new(null!, new Banks(), repo, new BankReceiptParser(), [matcher], null!);
        using MemoryStream stream = new(Encoding.ASCII.GetBytes(text.ToString()));
        Guid id = await service.BankReceiptFlowUploadAsync(stream, "TEJ14050901WA001.091", 1, user, "load-test", default);
        BankReceiptDisplayDto preview = await service.BankReceiptFlowValidateAsync(id,user,default);
        Assert.Equal(count, preview.ActualRecordCount);
        Assert.Equal(0, matcher.Calls);
        repo.Duplicates.Add(preview.SampleRows[0].Hash);
        BankReceiptImport parsed = await repo.Get(id, user, default);
        string lastHash = parsed.Rows[^1].Hash;
        if (missingLastSubscriber) repo.Duplicates.Add(lastHash);
        using CancellationTokenSource deadline = new(TimeSpan.FromSeconds(15));
        Stopwatch watch = Stopwatch.StartNew();
        BankReceiptReconcileDto result = await service.BankReceiptFlowReconcileAsync(id,user,deadline.Token);
        watch.Stop();
        Assert.True(watch.Elapsed < TimeSpan.FromSeconds(15));
        Assert.Equal(1, matcher.Calls);
        Assert.Equal(count, matcher.Rows);
        int missingCount = missingLastSubscriber ? 1 : 0;
        Assert.Equal(count-1-missingCount, result.EligibleCount);
        Assert.Equal(1, result.DuplicateCount);
        Assert.Equal(count-missingCount, repo.LastDuplicateLookupHashes.Length);
        if (missingLastSubscriber)
        {
            Assert.DoesNotContain(lastHash, repo.LastDuplicateLookupHashes);
            Assert.Contains(result.Rows[^1].Issues, issue => issue.Code == "UnknownBillId");
            Assert.DoesNotContain(result.Rows[^1].Issues, issue => issue.Code == "AlreadyPaid");
        }
        Assert.Equal(123000L*(count-1-missingCount),result.EligibleAmount);
        Assert.Equal(result.EligibleCount,result.WaterCount+result.ServiceLinkCount);
        Assert.All(result.Rows,row => Assert.Null(row.InvoiceId));
        Console.WriteLine($"PASS in-memory reconciliation {count} rows: {watch.Elapsed.TotalMilliseconds:F0} ms (no database).");
        BankReceiptImport saved = await repo.Get(id, user, default);
        int payloadBytes = Encoding.Unicode.GetByteCount(JsonSerializer.Serialize(saved));
        int responseBytes = JsonSerializer.SerializeToUtf8Bytes(result).Length;
        Console.WriteLine($"Reconciliation payload sizes for {count} rows: original file {saved.Content.Length:N0} bytes, NVARCHAR payload {payloadBytes:N0} bytes, UTF-8 response {responseBytes:N0} bytes (before HTTP envelope/compression).");
    }

    private sealed class CountingMatcher(bool missingLastSubscriber) : IBankReceiptReconciliationService
    {
        public int Calls { get; private set; }
        public int Rows { get; private set; }
        public Task<IReadOnlyDictionary<int,BankReceiptMatch>> Reconcile(IReadOnlyCollection<BankReceiptRow> rows,CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            Calls++;
            Rows += rows.Count;
            IReadOnlyDictionary<int,BankReceiptMatch> matches = rows.ToDictionary(row=>row.LineNumber,_=>new BankReceiptMatch(null,null,[]));
            if (missingLastSubscriber && matches is Dictionary<int, BankReceiptMatch> result)
                result[rows.Max(row => row.LineNumber)] = new BankReceiptMatch(null, null, [new BankReceiptIssue("UnknownBillId", "Missing")]);
            return Task.FromResult(matches);
        }
    }
}
