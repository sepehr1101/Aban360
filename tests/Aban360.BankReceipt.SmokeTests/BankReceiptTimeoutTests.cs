using System.Text;
using Aban360.Common.Extensions;
using Aban360.PaymentPool.Application.Features.BankReceipt.Contracts;
using Aban360.PaymentPool.Application.Features.BankReceipt.Implementations;
using Aban360.PaymentPool.Application.Features.BankReceipt.Services;
using Aban360.PaymentPool.Domain.Features.BankReceipt.Dto;
using Aban360.PaymentPool.Domain.Features.BankReceipt.Entities;
using Aban360.PaymentPool.Domain.Features.Remuneration.Entities;
using Aban360.PaymentPool.Persistence.Features.BankReceipt.Contracts;
using Xunit;

public sealed class BankReceiptTimeoutTests
{
    [Theory]
    [InlineData("read", "BankReceiptImport")]
    [InlineData("bank", "خواندن اطلاعات بانک")]
    [InlineData("duplicates", "کنترل پرداخت تکراری")]
    [InlineData("match", "تطبیق مشترک و شهر")]
    [InlineData("save", "ذخیره نتیجه مغایرت‌گیری")]
    public async Task ReconcileReportsTheFailingStage(string stage, string expected)
    {
        string bill = TransactionIdGenerator.GenerateBillId("123456", "091");
        string payment = TransactionIdGenerator.GeneratePaymentId(123000, bill);
        string content = "1091181405100300000000000000000123000000000001\n0000015914051003" +
            bill.PadLeft(13, '0') + payment.PadLeft(13, '0') + "123456\n";
        BankReceiptImport import = new()
        {
            Id = Guid.NewGuid(), UserId = Guid.NewGuid(), BankId = 1,
            FileName = "TEJ14051003WA001.091", Content = Encoding.ASCII.GetBytes(content), Status = BankReceiptImportStatus.Validated
        };
        FaultingRepository repository = new(stage);
        await repository.Create(import, default);
        BankReceiptService service = new(null!, new FaultingBank(stage), repository, new BankReceiptParser(),
            [new FaultingMatcher(stage)], null!);

        BankReceiptOperationTimeoutException error = await Assert.ThrowsAsync<BankReceiptOperationTimeoutException>(
            () => service.BankReceiptFlowReconcileAsync(import.Id, import.UserId, default));
        Assert.Contains(expected, error.Message);
        Assert.IsType<TimeoutException>(error.InnerException);
        Assert.Contains("simulated timeout", error.InnerException!.Message);
    }

    [Fact]
    public async Task SpecificSqlStageIsNotOverwrittenByOuterStage()
    {
        BankReceiptOperationTimeoutException exception = await Assert.ThrowsAsync<BankReceiptOperationTimeoutException>(() =>
            BankReceiptTimeout.RunAsync("تطبیق مشترک و شهر", () => BankReceiptTimeout.RunAsync("Db70.dbo.T52 (بسته 2)",
                () => Task.FromException<int>(new TimeoutException("SQL timeout")))));
        Assert.Contains("Db70.dbo.T52 (بسته 2)", exception.Message);
        Assert.DoesNotContain("تطبیق مشترک و شهر", exception.Message);
        Assert.IsType<TimeoutException>(exception.InnerException);
    }

    [Fact]
    public async Task NonTimeoutAndCancellationAreNotChanged()
    {
        OperationCanceledException cancelled = new();
        InvalidOperationException invalid = new("not a timeout");
        Assert.Same(cancelled, await Assert.ThrowsAsync<OperationCanceledException>(() =>
            BankReceiptTimeout.RunAsync("test", () => Task.FromException(cancelled))));
        Assert.Same(invalid, await Assert.ThrowsAsync<InvalidOperationException>(() =>
            BankReceiptTimeout.RunAsync("test", () => Task.FromException(invalid))));
    }

    [Fact]
    public async Task ConnectionPoolTimeoutIsLabelled()
    {
        BankReceiptOperationTimeoutException error = await Assert.ThrowsAsync<BankReceiptOperationTimeoutException>(() =>
            BankReceiptTimeout.RunAsync("Atlas / connection", () => Task.FromException(new InvalidOperationException("Timeout expired. The timeout period elapsed prior to obtaining a connection from the pool."))));
        Assert.Contains("Atlas / connection", error.Message);
    }

    private static void FailIf(string stage, string target)
    {
        if (stage == target) throw new TimeoutException("simulated timeout");
    }

    private sealed class FaultingRepository(string stage) : IBankReceiptImportRepository
    {
        private readonly MemoryRepository _inner = new();
        public Task Create(BankReceiptImport import, CancellationToken token) => _inner.Create(import, token);
        public Task<BankReceiptImport> Get(Guid id, Guid userId, CancellationToken token)
        {
            FailIf(stage, "read");
            return _inner.Get(id, userId, token);
        }
        public Task Save(BankReceiptImport import, int version, CancellationToken token)
        {
            FailIf(stage, "save");
            return _inner.Save(import, version, token);
        }
        public Task<IReadOnlySet<string>> FindCommittedPayments(IEnumerable<BankReceiptRow> rows, CancellationToken token)
        {
            FailIf(stage, "duplicates");
            return _inner.FindCommittedPayments(rows, token);
        }
        public Task<IReadOnlyList<BankReceiptFileListItemDto>> List(Guid userId, int page, int pageSize, CancellationToken token) => _inner.List(userId, page, pageSize, token);
        public Task<int> Commit(BankReceiptImport import, int version, CancellationToken token) => _inner.Commit(import, version, token);
    }

    private sealed class FaultingBank(string stage) : IBankReceiptBankQueryService
    {
        public Task<Bank> Get(short id)
        {
            FailIf(stage, "bank");
            return new Banks().Get(id);
        }
        public Task<ICollection<Bank>> Get() => throw new NotSupportedException();
    }

    private sealed class FaultingMatcher(string stage) : IBankReceiptReconciliationService
    {
        public Task<IReadOnlyDictionary<int, BankReceiptMatch>> Reconcile(IReadOnlyCollection<BankReceiptRow> rows, CancellationToken token)
        {
            FailIf(stage, "match");
            return new Matches().Reconcile(rows, token);
        }
    }
}
