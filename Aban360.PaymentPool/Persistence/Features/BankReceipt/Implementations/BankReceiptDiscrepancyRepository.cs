using Aban360.Common.Exceptions;
using Aban360.PaymentPool.Domain.Features.BankReceipt.Dto;
using Aban360.PaymentPool.Domain.Features.BankReceipt.Entities;
using Aban360.PaymentPool.Persistence.Features.BankReceipt.Contracts;
using Dapper;
using Microsoft.Extensions.Configuration;
using System.Text.Json;

namespace Aban360.PaymentPool.Persistence.Features.BankReceipt.Implementations
{
    internal sealed class BankReceiptDiscrepancyRepository : BankReceiptAtlasConnection, IBankReceiptDiscrepancyRepository
    {
        public BankReceiptDiscrepancyRepository(IConfiguration configuration) : base(configuration) { }
        public async Task<BankReceiptDiscrepancyReportDto> Report(DateTime fromUtc, DateTime toUtcExclusive,
            Guid userId, int pageNumber, int pageSize, bool? hasDescription, bool? isActive, CancellationToken cancellationToken)
        {
            using var connection = CreateAtlasConnection();
            using var result = await connection.QueryMultipleAsync(new CommandDefinition(@"
                SELECT COUNT(*) FROM [PaymentPool].[BankReceiptDiscrepancy]
                WHERE UserId=@userId AND UploadedAt>=@fromUtc AND UploadedAt<@toUtcExclusive
                    AND (@hasDescription IS NULL OR CASE WHEN Description IS NULL THEN 0 ELSE 1 END=@hasDescription)
                    AND (@isActive IS NULL OR IsActive=@isActive);
                SELECT Snapshot, IsActive, Description, DescribedBy, DescribedAt, AttachmentContentType
                FROM [PaymentPool].[BankReceiptDiscrepancy]
                WHERE UserId=@userId AND UploadedAt>=@fromUtc AND UploadedAt<@toUtcExclusive
                    AND (@hasDescription IS NULL OR CASE WHEN Description IS NULL THEN 0 ELSE 1 END=@hasDescription)
                    AND (@isActive IS NULL OR IsActive=@isActive)
                ORDER BY UploadedAt DESC, ImportId, LineNumber
                OFFSET @offset ROWS FETCH NEXT @pageSize ROWS ONLY;",
                new { fromUtc, toUtcExclusive, userId, hasDescription, isActive, offset = (pageNumber - 1) * pageSize, pageSize },
                cancellationToken: cancellationToken));
            int total = await result.ReadSingleAsync<int>();
            var records = await result.ReadAsync<DiscrepancyRecord>();
            var items = records.Select(record =>
            {
                var item = JsonSerializer.Deserialize<BankReceiptDiscrepancy>(record.Snapshot)!;
                item.IsActive = record.IsActive;
                item.Description = record.Description;
                item.DescribedBy = record.DescribedBy;
                item.DescribedAt = record.DescribedAt;
                item.AttachmentContentType = record.AttachmentContentType;
                return item;
            }).ToArray();
            return new(total, pageNumber, pageSize, items);
        }
        public Task Describe(Guid importId, int lineNumber, string description, Guid userId, CancellationToken cancellationToken)
            => Resolve(importId, lineNumber, description, null, userId, cancellationToken);

        public async Task Resolve(Guid importId, int lineNumber, string description, BankReceiptDiscrepancyAttachment? attachment, Guid userId, CancellationToken cancellationToken)
        {
            using Microsoft.Data.SqlClient.SqlConnection connection = CreateAtlasConnection();
            int changed = await connection.ExecuteAsync(new CommandDefinition(@"
                UPDATE [PaymentPool].[BankReceiptDiscrepancy]
                SET Description=@description, DescribedBy=@userId, DescribedAt=@now,
                    AttachmentBase64=@content, AttachmentContentType=@contentType
                WHERE ImportId=@importId AND LineNumber=@lineNumber AND UserId=@userId
                    AND IsActive=1 AND Description IS NULL;",
                new { importId, lineNumber, description, userId, now = DateTime.UtcNow,
                    content = new DbString { Value = attachment?.ImageBase64, IsAnsi = true, Length = -1 }, contentType = attachment?.ContentType }, cancellationToken: cancellationToken));
            if (changed != 1)
                throw new BaseException("مغایرت فعال یافت نشد، دسترسی ندارید یا شرح آن قبلاً ثبت شده است؛ شرح قابل تغییر نیست.");
        }
        public async Task<BankReceiptDiscrepancyAttachment?> GetAttachment(Guid importId, int lineNumber, Guid userId, CancellationToken cancellationToken)
        {
            using Microsoft.Data.SqlClient.SqlConnection connection = CreateAtlasConnection();
            return await connection.QuerySingleOrDefaultAsync<BankReceiptDiscrepancyAttachment>(new CommandDefinition(@"
                SELECT AttachmentBase64 AS ImageBase64, AttachmentContentType AS ContentType
                FROM [PaymentPool].[BankReceiptDiscrepancy]
                WHERE ImportId=@importId AND LineNumber=@lineNumber AND UserId=@userId
                  AND Description IS NOT NULL AND AttachmentBase64 IS NOT NULL;",
                new { importId, lineNumber, userId }, cancellationToken: cancellationToken));
        }
        private sealed class DiscrepancyRecord
        {
            public string Snapshot { get; set; } = string.Empty;
            public bool IsActive { get; set; }
            public string? Description { get; set; }
            public Guid? DescribedBy { get; set; }
            public DateTime? DescribedAt { get; set; }
            public string? AttachmentContentType { get; set; }
        }
    }
}
