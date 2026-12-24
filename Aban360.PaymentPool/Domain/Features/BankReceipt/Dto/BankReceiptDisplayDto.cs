using System.Text.Json.Serialization;
using Aban360.PaymentPool.Domain.Features.BankReceipt.Entities;

namespace Aban360.PaymentPool.Domain.Features.BankReceipt.Dto
{
    public sealed class BankReceiptDisplayDto
    {
        public Guid Id { get; set; }
        public int Version { get; set; }
        public string FileName { get; set; } = string.Empty;
        public string BankName { get; set; } = string.Empty;
        public BankReceiptImportStatus Status { get; set; }
        public BankReceiptHeader? Header { get; set; }
        public int ActualRecordCount { get; set; }
        public long ActualAmount { get; set; }
        public int InvalidRecordCount { get; set; }
        public int ExcludedRecordCount { get; set; }
        public bool CanConfirm { get; set; }
        public List<BankReceiptIssue> Issues { get; set; } = new();
        public List<BankReceiptRow> SampleRows { get; set; } = new();
    }
    public sealed record BankReceiptConfirmDto(int Version, [property: JsonRequired] bool Confirmed);
    public sealed record BankReceiptReconcileDto(int Version, int TotalCount, int InvalidCount, List<BankReceiptRow> Rows)
    {
        public bool CanConfirm { get; init; }
        public int ExcludedRecordCount => Rows.Count(r => r.IsExcluded);
        public long TotalAmount => Rows.Sum(r => r.Amount);
        public int EligibleCount => Rows.Count(r => r.CanPost);
        public long EligibleAmount => Rows.Where(r => r.CanPost).Sum(r => r.Amount);
        public int WaterCount => Rows.Count(r => r.CanPost && r.TransactionTypeCode == 1);
        public long WaterAmount => Rows.Where(r => r.CanPost && r.TransactionTypeCode == 1).Sum(r => r.Amount);
        public int ServiceLinkCount => Rows.Count(r => r.CanPost && r.TransactionTypeCode == 0);
        public long ServiceLinkAmount => Rows.Where(r => r.CanPost && r.TransactionTypeCode == 0).Sum(r => r.Amount);
        public long ExcludedAmount => Rows.Where(r => r.IsExcluded).Sum(r => r.Amount);
        public int DuplicateCount => Rows.Count(IsDuplicate);
        public long DuplicateAmount => Rows.Where(IsDuplicate).Sum(r => r.Amount);
        private static bool IsDuplicate(BankReceiptRow row) => row.Issues.Any(i => i.Code is "DuplicateRow" or "AlreadyPaid");
    }
}
