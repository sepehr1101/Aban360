using Aban360.PaymentPool.Application.Features.BankReceipt.Services;
using Aban360.PaymentPool.Domain.Features.BankReceipt.Dto;
using System.Text;
using System.Text.Json;
using Aban360.Common.Exceptions;
using Aban360.Common.Extensions;
using Aban360.PaymentPool.Application.Features.BankReceipt.Contracts;
using Aban360.PaymentPool.Application.Features.BankReceipt.Implementations;
using Aban360.PaymentPool.Domain.Features.BankReceipt.Entities;
using Aban360.PaymentPool.Domain.Features.Remuneration.Entities;
using Aban360.PaymentPool.Persistence.Features.BankReceipt.Contracts;
using Aban360.PaymentPool.Persistence.Features.BankReceipt.Implementations;
using Aban360.PaymentPool.Persistence.Extensions;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

public sealed class ExistingScenariosTests
{
    [Xunit.Fact]
    public Task ExistingScenarios() => Main([]);

    internal static async Task Main(string[] args)
    {

        int checks = 0;
        void Check(bool value, string name) { if (!value) throw new Exception(name); checks++; }
        ServiceCollection services = new();
        services.AddSingleton<IConfiguration>(new ConfigurationBuilder().Build());
        services.AddPaymentPoolPersistenceInjections();
        using (ServiceProvider provider = services.BuildServiceProvider())
        using (IServiceScope scope = provider.CreateScope())
        {
            Check(scope.ServiceProvider.GetServices<IBankReceiptReconciliationService>().Single() is BankReceiptReconciliationService,
                "production reconciliation is registered in PaymentPool persistence");
            Check(scope.ServiceProvider.GetServices<IBankReceiptDistributionService>().Single() is BankReceiptDistributionService,
                "production distribution is registered in PaymentPool persistence");
        }
        Check(BankReceiptDistributionService.GetPaymentKind("12310012") == "1", "water receipt distribution");
        Check(BankReceiptDistributionService.GetPaymentKind("12300012") == "0", "service-link receipt distribution");
        Check(BankReceiptDistributionService.GetPaymentKind("12350012") == null, "unsupported receipt distribution type");
        Check(BankReceiptDistributionService.TryFormatPaymentDate("14050901", out string paymentDate) &&
            paymentDate == "1405/09/01", "regional payment date formatting");
        Check(!BankReceiptDistributionService.TryFormatPaymentDate("14051301", out _), "invalid regional payment date rejected");
        async Task Reject(Func<Task> action, string name)
        {
            try { await action(); } catch (BaseException) { checks++; return; }
            throw new Exception(name);
        }
        string bill = TransactionIdGenerator.GenerateBillId("123456", "091");
        string pay = TransactionIdGenerator.GeneratePaymentId(123000, bill);
        string row = "0000015914040101" + bill.PadLeft(13, '0') + pay.PadLeft(13, '0') + "123456";
        string header = "10911814040101" + "00000000000000000123" + "000000000001";
        string text = header + "\r\n" + row + "\r\n";
        BankReceiptImport Import(string data) => new() { FileName = "TEJ14040101WA001.091", Content = Encoding.ASCII.GetBytes(data) };
        var parser = new BankReceiptParser();
        var good = Import(text);
        parser.Parse(good, "18", "TEJ");
        Check(good.Issues.Count == 0 && good.Rows.Single().Issues.Count == 0, "valid 8-digit layout");
        Check(good.Header!.Amount == 123000 && good.Rows[0].Amount == 123000, "thousand-rial conversion");
        Check(good.Rows[0].BillId == bill && good.Rows[0].PayDate == "14040101", "field offsets and padding");
        BankReceiptImport lowerCase = Import(text);
        lowerCase.FileName = good.FileName.ToLowerInvariant();
        parser.Parse(lowerCase, "18", "TEJ");
        Check(lowerCase.Issues.Count == 0, "bank filename is case-insensitive");
        BankReceiptImport mellat = Import(text.Replace("10911814040101", "10911214040101"));
        mellat.FileName = "CMP14040101WA001.0091";
        parser.Parse(mellat, "12", "MLT");
        Check(mellat.Issues.Count == 0, "Mellat CMP prefix and padded subsidiary");
        mellat.FileName = "CMP14040101WA001.0092";
        parser.Parse(mellat, "12", "MLT");
        Check(mellat.Issues.Any(i => i.Code == "SubUtilityCode"), "padded subsidiary must still match header");
        BankReceiptImport composite = Import(text.Replace("10911814040101", "10001214040101"));
        composite.FileName = "MLT14040101WA247CMP.1336";
        parser.Parse(composite, "12", "MLT");
        Check(composite.Issues.Count == 0, "Mellat composite filename with zero subsidiary");
        parser.Parse(composite, "18", "TEJ");
        Check(composite.Issues.Any(i => i.Code == "FileName"), "composite filename restricted to Mellat");

        Check(BankReceiptReconciliationService.Match(true, true).Issues.Count == 0 &&
            BankReceiptReconciliationService.Match(true, true).InvoiceId == null, "valid payment without installment");
        Check(BankReceiptReconciliationService.Match(false, true).Issues.Count == 0, "current warehouse bill does not require T52 mapping");
        Check(BankReceiptReconciliationService.Match(false, false).Issues.Single().Code == "OutsideIsfahan", "missing bill outside city");
        Check(BankReceiptReconciliationService.Match(true, false).Issues.Single().Code == "UnknownBillId", "unknown customer");
        Check(good.Rows[0].TransactionTypeCode == 0 && good.Rows[0].PaymentMethodCode == 59 && good.Rows[0].PaymentMethodTitle == "اینترنت", "preview metadata");
        BankReceiptImport dateChanged = Import(text.Replace("0000015914040101", "0000015914040102"));
        parser.Parse(dateChanged, "18", "TEJ");
        Check(dateChanged.Rows[0].Hash != good.Rows[0].Hash, "same identifiers on different dates are different events");
        var badDate = Import(text.Replace("14040101", "14041301")); parser.Parse(badDate, "18", "TEJ");
        Check(badDate.Issues.Any(i => i.Code == "SendDate") && badDate.Rows[0].Issues.Any(i => i.Code == "PayDate"), "invalid dates");
        var badCount = Import(text.Replace("000000000001\r", "000000000002\r")); parser.Parse(badCount, "18", "TEJ");
        Check(badCount.Issues.Any(i => i.Code == "Count"), "header count mismatch");
        var badAmount = Import(text.Replace("00000000000000000123", "00000000000000000124")); parser.Parse(badAmount, "18", "TEJ");
        Check(badAmount.Issues.Any(i => i.Code == "Total"), "header sum mismatch");
        var duplicate = Import(text + row); parser.Parse(duplicate, "18", "TEJ");
        Check(duplicate.Rows[1].Issues.Any(i => i.Code == "DuplicateRow"), "duplicate rows");
        var malformed = Import(header + "\n123"); parser.Parse(malformed, "18", "TEJ");
        Check(malformed.Issues.Any(i => i.Code == "RowStructure"), "short row");
        var old = Import(text.Replace("14040101", "040101")); parser.Parse(old, "18", "TEJ");
        Check(old.Issues.Any(i => i.Code == "Header"), "old date format rejected");
        var legacyHeader = Import("10911814040101000000012300000001\r\n" + row); parser.Parse(legacyHeader, "18", "TEJ");
        Check(legacyHeader.Issues.Any(i => i.Code == "Header"), "32-digit header rejected");
        var corrupt = Import(text); corrupt.Content[0] = 255; parser.Parse(corrupt, "18", "TEJ");
        Check(corrupt.Issues.Any(i => i.Code == "Encoding"), "invalid encoding");
        var tampered = Import(text[..^4] + "00\r\n"); parser.Parse(tampered, "19", "MLI");
        Check(tampered.Issues.Any(i => i.Code == "Bank"), "bank mismatch");
        var wrongChecksum = Import(text.Replace(pay.PadLeft(13, '0'), (pay[..^1] + (pay[^1] == '9' ? '0' : '9')).PadLeft(13, '0')));
        parser.Parse(wrongChecksum, "18", "TEJ");
        Check(wrongChecksum.Rows[0].Issues.Any(i => i.Code == "PaymentId"), "payment checksum");
        var nonWater = Import(text.Replace(bill.PadLeft(13, '0'), (bill[..^2] + "2" + bill[^1]).PadLeft(13, '0')));
        parser.Parse(nonWater, "18", "TEJ");
        Check(nonWater.Rows[0].Issues.Any(i => i.Code == "NotWater"), "non-water payment flagged");
        var repo = new MemoryRepository();
        var user = Guid.NewGuid();
        var handler = new BankReceiptService(null!, new Banks(), repo, parser, Array.Empty<IBankReceiptReconciliationService>(), null!);
        var id = await handler.BankReceiptFlowUploadAsync(new MemoryStream(Encoding.ASCII.GetBytes(text)), good.FileName, 1, user, "tester", default);
        await Reject(() => handler.BankReceiptFlowConfirmAsync(id, user, new(0, true), default), "confirm before validation");
        await Reject(() => handler.BankReceiptFlowReconcileAsync(id, user, default), "reconcile before validation");
        await Reject(() => handler.BankReceiptFlowDisplayAsync(id, Guid.NewGuid(), default), "owner isolation");
        var valid = await handler.BankReceiptFlowValidateAsync(id, user, default);
        Check(valid.SampleRows.Count == 1 && !valid.CanConfirm, "preview before reconciliation");
        var pending = await handler.BankReceiptFlowReconcileAsync(id, user, default);
        Check(pending.InvalidCount == 1 && pending.Rows[0].Issues.Any(i => i.Code == "ReconciliationPending"), "missing adapter blocks");
        await Reject(() => handler.BankReceiptFlowConfirmAsync(id, user, new(pending.Version, true), default), "unresolved cannot commit");
        handler = new(null!, new Banks(), repo, parser, new[] { new Matches() }, null!);
        var reconciled = await handler.BankReceiptFlowReconcileAsync(id, user, default);
        await Reject(() => handler.BankReceiptFlowConfirmAsync(id, user, new(reconciled.Version - 1, true), default), "stale version");
        int? uploader = await handler.BankReceiptFlowConfirmAsync(id, user, new(reconciled.Version, true), default);
        Check(uploader == 42 && repo.Commits == 1, "commit matched payments");
        Check(await handler.BankReceiptFlowConfirmAsync(id, user, new(reconciled.Version, true), default) == 42 && repo.Commits == 1, "idempotent confirmation");
        await Reject(() => handler.BankReceiptFlowValidateAsync(id, user, default), "committed file immutable");
        // Preview returns at most ten distinct rows, even for a larger valid file.
        var manyRows = Enumerable.Range(1, 15).Select(n =>
        {
            var b = TransactionIdGenerator.GenerateBillId((123456 + n).ToString(), "091");
            var p = TransactionIdGenerator.GeneratePaymentId(123000, b);
            return "0000015914040101" + b.PadLeft(13, '0') + p.PadLeft(13, '0') + "123456";
        });
        var manyText = "10911814040101" + "00000000000000001845" + "000000000015\n" + string.Join("\n", manyRows);
        var manyId = await handler.BankReceiptFlowUploadAsync(new MemoryStream(Encoding.ASCII.GetBytes(manyText)), good.FileName, 1, user, "tester", default);
        var preview = await handler.BankReceiptFlowValidateAsync(manyId, user, default);
        Check(preview.ActualRecordCount == 15 && preview.SampleRows.Count == 10 && preview.SampleRows.Select(r => r.LineNumber).Distinct().Count() == 10, "random preview size");
        Check(preview.Issues.Count == 0 && preview.InvalidRecordCount == 0, "multi-row totals");
        repo.Duplicates.Add(preview.SampleRows[0].Hash);
        var repeats = await handler.BankReceiptFlowReconcileAsync(manyId, user, default);
        Check(repeats.InvalidCount == 1 && repeats.Rows.Any(r => r.Issues.Any(i => i.Code == "AlreadyPaid")), "database duplicate");
        Check(repeats.CanConfirm && repeats.Rows.Count(r => r.CanPost) == 14, "duplicate excluded and remaining rows eligible");
        repo.Duplicates.Clear();
        handler = new(null!, new Banks(), repo, parser, new[] { new Matches("OutsideIsfahan") }, null!);
        var outside = await handler.BankReceiptFlowReconcileAsync(manyId, user, default);
        Check(outside.InvalidCount == 15 && outside.Rows.All(r => r.Issues.Any(i => i.Code == "OutsideIsfahan")), "city mismatches exposed");
        await Reject(() => handler.BankReceiptFlowConfirmAsync(manyId, user, new(outside.Version, true), default), "city mismatch blocks commit");
        handler = new(null!, new Banks(), repo, parser, new[] { new Matches("UnknownBillId") }, null!);
        var unknown = await handler.BankReceiptFlowReconcileAsync(manyId, user, default);
        Check(unknown.InvalidCount == 15 && unknown.Rows.All(r => r.Issues.Any(i => i.Code == "UnknownBillId")), "unknown bills exposed");
        await Reject(() => handler.BankReceiptFlowUploadAsync(new MemoryStream(), good.FileName, 1, user, "tester", default), "empty file");
        Check(unknown.Rows.All(r => r.IsExcluded && r.ExclusionReasons.All(i => i.Message.Any(c => c >= '\u0600' && c <= '\u06ff'))), "excluded rows have Persian reasons");
        int uploadsBeforeInvalid = repo.CreatedCount;
        await Reject(() => handler.BankReceiptFlowUploadAsync(new MemoryStream([0x50, 0x4B, 0x03, 0x04]), good.FileName, 1, user, "tester", default), "binary file rejected at upload");
        await Reject(() => handler.BankReceiptFlowUploadAsync(new MemoryStream(Encoding.ASCII.GetBytes("ordinary text")), good.FileName, 1, user, "tester", default), "arbitrary text rejected at upload");
        await Reject(() => handler.BankReceiptFlowUploadAsync(new MemoryStream(Encoding.ASCII.GetBytes(header + "\n123")), good.FileName, 1, user, "tester", default), "malformed row rejected at upload");
        await Reject(() => handler.BankReceiptFlowUploadAsync(new MemoryStream(Encoding.ASCII.GetBytes(header + "\n" + row + "\n123")), good.FileName, 1, user, "tester", default), "mixed malformed rows rejected at upload");
        await Reject(() => handler.BankReceiptFlowUploadAsync(new MemoryStream(Encoding.ASCII.GetBytes(header)), good.FileName, 1, user, "tester", default), "header-only file rejected at upload");
        await Reject(() => handler.BankReceiptFlowUploadAsync(new MemoryStream(Encoding.ASCII.GetBytes(text)), "TEJ14040101WA001.092", 1, user, "tester", default), "wrong subsidiary rejected at upload");
        await Reject(() => handler.BankReceiptFlowUploadAsync(new MemoryStream(Encoding.ASCII.GetBytes(text)), "receipt.txt", 1, user, "tester", default), "wrong filename rejected at upload");
        Check(repo.CreatedCount == uploadsBeforeInvalid, "invalid uploads are never persisted");
        BankReceiptImport legacyMalformed = Import(header + "\n" + row + "\n123");
        legacyMalformed.Id = Guid.NewGuid();
        legacyMalformed.UserId = user;
        legacyMalformed.BankId = 1;
        legacyMalformed.Status = BankReceiptImportStatus.Validated;
        await repo.Create(legacyMalformed, default);
        await Reject(() => handler.BankReceiptFlowValidateAsync(legacyMalformed.Id, user, default), "legacy malformed file cannot validate");
        await Reject(() => handler.BankReceiptFlowReconcileAsync(legacyMalformed.Id, user, default), "legacy malformed file cannot reconcile");
        parser.Parse(legacyMalformed, "18", "TEJ");
        legacyMalformed.Status = BankReceiptImportStatus.Reconciled;
        legacyMalformed.Rows[0].InvoiceId = 1;
        legacyMalformed.Rows[0].InvoiceInstallmentId = 2;
        await repo.Save(legacyMalformed, 0, default);
        await Reject(() => handler.BankReceiptFlowConfirmAsync(legacyMalformed.Id, user, new(1, true), default), "legacy malformed reconciled file cannot commit");
        Check(await handler.BankReceiptFlowConfirmAsync(manyId, user, new(unknown.Version, false), default) == null
            && (await handler.BankReceiptFlowDisplayAsync(manyId, user, default)).Status == BankReceiptImportStatus.Rejected
            && repo.Commits == 1, "rejection is recorded without payments");
        await Reject(() => handler.BankReceiptFlowConfirmAsync(manyId, user, new(unknown.Version, true), default), "rejected file cannot post");
        handler = new(null!, new Banks(), repo, parser, new[] { new Matches() }, null!);
        string partialText = "10911814040101" + "00000000000000000246" + "000000000002\n" +
            row + "\n" + row[..6] + "00" + row[8..];
        var partialId = await handler.BankReceiptFlowUploadAsync(new MemoryStream(Encoding.ASCII.GetBytes(partialText)), good.FileName, 1, user, "tester", default);
        await handler.BankReceiptFlowValidateAsync(partialId, user, default);
        var partial = await handler.BankReceiptFlowReconcileAsync(partialId, user, default);
        Check(partial.CanConfirm && partial.ExcludedRecordCount == 1, "structurally valid payment with discrepancy is excluded");
        Check(await handler.BankReceiptFlowConfirmAsync(partialId, user, new(partial.Version, true), default) == 42
            && repo.LastPostedCount == 1, "only eligible payment posted");
        Guid changedId = await handler.BankReceiptFlowUploadAsync(new MemoryStream(Encoding.ASCII.GetBytes(text)), good.FileName, 1, user, "tester", default);
        await handler.BankReceiptFlowValidateAsync(changedId, user, default);
        BankReceiptReconcileDto beforeChange = await handler.BankReceiptFlowReconcileAsync(changedId, user, default);
        int commitsBeforeChange = repo.Commits;
        BankReceiptService changed = new(null!, new Banks(), repo, parser, new[] { new Matches("HistoricalDuplicate") }, null!);
        await Reject(() => changed.BankReceiptFlowConfirmAsync(changedId, user, new(beforeChange.Version, true), default), "new historical duplicate blocks confirmation");
        BankReceiptDisplayDto afterChange = await changed.BankReceiptFlowDisplayAsync(changedId, user, default);
        Check(afterChange.Version == beforeChange.Version + 1 && !afterChange.CanConfirm &&
            afterChange.SampleRows.Single().Issues.Any(i => i.Code == "HistoricalDuplicate") && repo.Commits == commitsBeforeChange,
            "confirmation persists the new discrepancy without committing");
        checks += await DiscrepancyChecks.Run(user, manyId);
        checks += await BankReceiptManagementChecks.Run();
        if (args.Length == 1)
        {
            foreach ((string filename, string bankCode, string prefix, int count, long amount) in new[]
            {
                ("MSK14050901WA218.163", "14", "MSK", 156, 1556007000L),
                ("REF14050901WA843.163", "13", "REF", 582, 4077263000L),
                ("MLT14050901WA247CMP.1336", "12", "MLT", 945, 20610092000L)
            })
            {
                MemoryRepository sampleRepo = new();
                BankReceiptService sampleService = new(null!, new Banks(bankCode, prefix), sampleRepo, parser, [], null!);
                using FileStream sample = File.OpenRead(Path.Combine(args[0], filename));
                Guid sampleId = await sampleService.BankReceiptFlowUploadAsync(sample, filename, 1, user, "tester", default);
                BankReceiptDisplayDto sampleDisplay = await sampleService.BankReceiptFlowValidateAsync(sampleId, user, default);
                Check(sampleDisplay.Issues.Count == 0 && sampleDisplay.ActualRecordCount == count &&
                    sampleDisplay.ActualAmount == amount, $"real bank sample {prefix}");
                Console.WriteLine($"PASS: {prefix} sample, {count} rows.");
            }
        }
        Console.WriteLine($"Passed {checks} bank receipt checks.");
    }
}

sealed class Banks(string bankCode = "18", string prefix = "TEJ") : IBankReceiptBankQueryService
{
    public Task<Bank> Get(short id) => Task.FromResult(new Bank { Id = id, BankName = "Test bank", CentralBankCode = bankCode, _3Char = prefix });
    public Task<ICollection<Bank>> Get() => throw new NotImplementedException();
}
sealed class Matches(string? issue = null) : IBankReceiptReconciliationService
{
    public Task<IReadOnlyDictionary<int, BankReceiptMatch>> Reconcile(IReadOnlyCollection<BankReceiptRow> rows, CancellationToken cancellationToken)
        => Task.FromResult<IReadOnlyDictionary<int, BankReceiptMatch>>(rows.ToDictionary(r => r.LineNumber, r => new BankReceiptMatch(null, null, issue == null ? Array.Empty<BankReceiptIssue>() : new[] { new BankReceiptIssue(issue, "Mismatch") })));
}
sealed class MemoryRepository : IBankReceiptImportRepository
{
    readonly Dictionary<Guid, string> _items = new();
    public HashSet<string> Duplicates { get; } = new();
    public string[] LastDuplicateLookupHashes { get; private set; } = [];
    public int Commits { get; private set; }
    public int LastPostedCount { get; private set; }
    public int CreatedCount => _items.Count;
    public Task Create(BankReceiptImport import, CancellationToken cancellationToken) { _items.Add(import.Id, JsonSerializer.Serialize(import)); return Task.CompletedTask; }
    public Task<BankReceiptImport> Get(Guid id, Guid userId, CancellationToken cancellationToken)
    {
        var item = JsonSerializer.Deserialize<BankReceiptImport>(_items[id])!;
        if (item.UserId != userId) throw new BaseException("owner");
        return Task.FromResult(item);
    }
    public Task<IReadOnlyList<BankReceiptFileListItemDto>> List(Guid userId, int page, int pageSize, CancellationToken cancellationToken)
        => throw new NotSupportedException();
    public async Task Save(BankReceiptImport import, int expectedVersion, CancellationToken cancellationToken)
    {
        var old = await Get(import.Id, import.UserId, cancellationToken);
        if (old.Version != expectedVersion) throw new BaseException("version");
        import.Version = expectedVersion + 1; _items[import.Id] = JsonSerializer.Serialize(import);
    }
    public Task<IReadOnlySet<string>> FindCommittedPayments(IEnumerable<BankReceiptRow> rows, CancellationToken cancellationToken)
    {
        LastDuplicateLookupHashes = rows.Select(row => row.Hash).ToArray();
        return Task.FromResult<IReadOnlySet<string>>(LastDuplicateLookupHashes.Where(Duplicates.Contains).ToHashSet());
    }
    public async Task<int> Commit(BankReceiptImport import, int expectedVersion, CancellationToken cancellationToken)
    {
        LastPostedCount = import.Rows.Count(r => r.CanPost);
        import.Status = BankReceiptImportStatus.Committed; import.UploaderId = 42;
        await Save(import, expectedVersion, cancellationToken); Commits++; return 42;
    }
}
