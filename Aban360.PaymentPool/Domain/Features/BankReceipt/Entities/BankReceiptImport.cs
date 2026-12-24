namespace Aban360.PaymentPool.Domain.Features.BankReceipt.Entities
{
    public enum BankReceiptImportStatus { Uploaded, Validated, Reconciled, Committed, Rejected }

    public sealed class BankReceiptImport
    {
        public Guid Id { get; set; }
        public Guid UserId { get; set; }
        public string Username { get; set; } = string.Empty;
        public short BankId { get; set; }
        public string BankName { get; set; } = string.Empty;
        public string FileName { get; set; } = string.Empty;
        public string FileHash { get; set; } = string.Empty;
        public byte[] Content { get; set; } = Array.Empty<byte>();
        public DateTime CreatedAt { get; set; }
        public BankReceiptImportStatus Status { get; set; }
        public int Version { get; set; }
        public int DataRowCount { get; set; }
        public BankReceiptHeader? Header { get; set; }
        public List<BankReceiptRow> Rows { get; set; } = new();
        public List<BankReceiptIssue> Issues { get; set; } = new();
        public bool HasBlockingFileIssues => Header == null || DataRowCount == 0 || Issues.Any(IsBlockingFileIssue);
        internal static bool IsBlockingFileIssue(BankReceiptIssue issue) =>
            issue.Code == "RowStructure" || issue.LineNumber == 1 ||
            (issue.LineNumber == null && issue.Code is not ("Count" or "Total"));
        public int? UploaderId { get; set; }
    }

    public sealed class BankReceiptHeader
    {
        public string UtilityCode { get; set; } = string.Empty;
        public string SubUtilityCode { get; set; } = string.Empty;
        public string BankCode { get; set; } = string.Empty;
        public string SendDate { get; set; } = string.Empty;
        public long Amount { get; set; }
        public int RecordCount { get; set; }
    }

    public sealed class BankReceiptRow
    {
        public int LineNumber { get; set; }
        public string RawData { get; set; } = string.Empty;
        public List<BankReceiptIssue> ExclusionReasons { get; set; } = new();
        public bool IsExcluded => ExclusionReasons.Count != 0;
        public bool IsMatched { get; set; }
        public bool CanPost => Issues.Count == 0 && !IsExcluded && IsMatched;
        public string BranchCode { get; set; } = string.Empty;
        public string BankCode { get; set; } = string.Empty;
        public short ChannelType { get; set; }
        public short PaymentMethodCode => ChannelType;
        public string? PaymentMethodTitle => ChannelType switch
        {
            2 => "خودپرداز", 3 => "حضور در شعبه", 5 => "اینترانت", 6 => "پیامک",
            7 => "تلفن بانک", 8 => "خود دریافت", 9 => "بانک دریافت", 13 => "وب کیوسک",
            14 => "پایانه فروش", 59 => "اینترنت", _ => null
        };
        public int? TransactionTypeCode => PaymentId.Length >= 6 && char.IsAsciiDigit(PaymentId[^5])
            ? PaymentId[^5] - '0' : null;
        public string TransactionTypeTitle => TransactionTypeCode switch
        {
            1 => "آب‌بها", 0 => "حق انشعاب", _ => "نوع پرداخت پشتیبانی‌نشده"
        };
        public string PayDate { get; set; } = string.Empty;
        public string BillId { get; set; } = string.Empty;
        public string PaymentId { get; set; } = string.Empty;
        public string ReferenceCode { get; set; } = string.Empty;
        public long Amount { get; set; }
        public string Hash { get; set; } = string.Empty;
        public long? InvoiceId { get; set; }
        public long? InvoiceInstallmentId { get; set; }
        public List<BankReceiptIssue> Issues { get; set; } = new();
    }

    public sealed record BankReceiptIssue(string Code, string Message, int? LineNumber = null);
}
