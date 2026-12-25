using Aban360.PaymentPool.Domain.Features.BankReceipt.Entities;

namespace Aban360.PaymentPool.Application.Features.BankReceipt.Contracts
{
    // Match subscriber and city only; bank receipts do not require an invoice or installment.
    public interface IBankReceiptReconciliationService
    {
        Task<IReadOnlyDictionary<int, BankReceiptMatch>> Reconcile(
            IReadOnlyCollection<BankReceiptRow> rows, CancellationToken cancellationToken);
    }
    public sealed record BankReceiptMatch(long? InvoiceId, long? InvoiceInstallmentId,
        IReadOnlyCollection<BankReceiptIssue> Issues);
}
