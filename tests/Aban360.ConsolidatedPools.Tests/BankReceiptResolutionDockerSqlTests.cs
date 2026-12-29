using System.Drawing;
using System.Drawing.Imaging;
using Aban360.Common.Exceptions;
using Aban360.PaymentPool.Application.Features.BankReceipt.Services;
using Aban360.PaymentPool.Domain.Features.BankReceipt.Dto;
using Aban360.PaymentPool.Domain.Features.BankReceipt.Entities;
using Aban360.PaymentPool.Persistence.Features.BankReceipt.Contracts;
using Dapper;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

internal static class BankReceiptResolutionDockerSqlTests
{
    internal static async Task RunAsync(string atlas, IServiceProvider services, Guid userId, short bankId)
    {
        IBankReceiptService service = services.GetRequiredService<IBankReceiptService>();
        IBankReceiptImportRepository repo = services.GetRequiredService<IBankReceiptImportRepository>();
        BankReceiptImport import = new()
        {
            Id = Guid.NewGuid(), UserId = userId, BankId = bankId, FileHash = Guid.NewGuid().ToString("N"),
            FileName = "resolution-fixture", CreatedAt = new DateTime(2025, 3, 21, 10, 0, 0, DateTimeKind.Utc),
            Status = BankReceiptImportStatus.Validated,
            Rows = Enumerable.Range(2, 4).Select(n => new BankReceiptRow
                { LineNumber = n, Amount = 123000, ExclusionReasons = [new("UnknownBillId", "Unknown bill", n)] }).ToList()
        };
        await repo.Create(import, default);
        await repo.Save(import, import.Version, default);

        BankReceiptDiscrepancyReportInputDto Filter(bool? described = null) => new()
        { FromDate = "1404/01/01", ToDate = "1404/01/01", HasDescription = described, PageSize = 200 };
        async Task<BankReceiptDiscrepancy> GetRow(int lineNumber) => (await service.BankReceiptDiscrepancyReportAsync(Filter(), userId, default))
            .Items.Single(row => row.ImportId == import.Id && row.LineNumber == lineNumber);
        byte[] png;
        using (Bitmap bitmap = new(32, 32))
        using (MemoryStream image = new())
        {
            bitmap.Save(image, ImageFormat.Png);
            png = image.ToArray();
        }

        Assert.False((await GetRow(2)).IsResolved);
        await Assert.ThrowsAsync<BaseException>(() => service.BankReceiptDiscrepancyResolveAsync(import.Id, 2, " ", new MemoryStream(png), userId, default));
        await Assert.ThrowsAsync<BaseException>(() => service.BankReceiptDiscrepancyResolveAsync(import.Id, 2, "invalid", new MemoryStream([1, 2, 3]), userId, default));
        await Assert.ThrowsAsync<BaseException>(() => service.BankReceiptDiscrepancyResolveAsync(import.Id, 2, "oversize", new MemoryStream(new byte[BankReceiptDiscrepancyAttachment.MaxBytes + 1]), userId, default));
        await Assert.ThrowsAsync<BaseException>(() => service.BankReceiptDiscrepancyResolveAsync(import.Id, 2, "foreign owner", new MemoryStream(png), Guid.NewGuid(), default));
        Assert.False((await GetRow(2)).IsResolved);
        Assert.Null(await service.BankReceiptDiscrepancyGetAttachmentAsync(import.Id, 2, userId, default));

        await service.BankReceiptDiscrepancyResolveAsync(import.Id, 2, "  refund documented  ", new MemoryStream(png), userId, default);
        BankReceiptDiscrepancy resolved = await GetRow(2);
        Assert.True(resolved.IsResolved && resolved.HasAttachment && !resolved.CanDescribe && resolved.IsActive);
        Assert.Equal("refund documented", resolved.Description);
        Assert.Equal(userId, resolved.DescribedBy);
        Assert.NotNull(resolved.DescribedAt);
        Assert.Equal("image/png", resolved.AttachmentContentType);
        BankReceiptDiscrepancyAttachment? attachment = await service.BankReceiptDiscrepancyGetAttachmentAsync(import.Id, 2, userId, default);
        Assert.NotNull(attachment);
        Assert.Equal(Convert.ToBase64String(png), attachment.ImageBase64);
        Assert.Null(await service.BankReceiptDiscrepancyGetAttachmentAsync(import.Id, 2, Guid.NewGuid(), default));
        await Assert.ThrowsAsync<BaseException>(() => service.BankReceiptDiscrepancyResolveAsync(import.Id, 2, "replace", new MemoryStream(png), userId, default));
        await Assert.ThrowsAsync<BaseException>(() => service.BankReceiptDiscrepancyDescribeAsync(import.Id, 2, new("replace"), userId, default));

        // Old JSON endpoint remains compatible; an old description-only row is also locked.
        await service.BankReceiptDiscrepancyDescribeAsync(import.Id, 3, new("legacy"), userId, default);
        BankReceiptDiscrepancy legacy = await GetRow(3);
        Assert.True(legacy.IsResolved && !legacy.HasAttachment && !legacy.CanDescribe);
        await Assert.ThrowsAsync<BaseException>(() => service.BankReceiptDiscrepancyResolveAsync(import.Id, 3, "add image later", new MemoryStream(png), userId, default));

        async Task<bool> Compete(string text)
        {
            try { await service.BankReceiptDiscrepancyResolveAsync(import.Id, 4, text, new MemoryStream(png), userId, default); return true; }
            catch (BaseException) { return false; }
        }
        Assert.Single((await Task.WhenAll(Compete("first"), Compete("second"))).Where(success => success));
        Assert.True((await GetRow(4)).IsResolved);
        Assert.Equal(3, (await service.BankReceiptDiscrepancyReportAsync(Filter(true), userId, default)).Items.Count(row => row.ImportId == import.Id));
        Assert.Single((await service.BankReceiptDiscrepancyReportAsync(Filter(false), userId, default)).Items.Where(row => row.ImportId == import.Id));

        await using SqlConnection connection = new(atlas);
        Assert.Equal(Convert.ToBase64String(png), await connection.QuerySingleAsync<string>(
            "SELECT AttachmentBase64 FROM PaymentPool.BankReceiptDiscrepancy WHERE ImportId=@id AND LineNumber=2", new { id = import.Id }));
        SqlException modification = await Assert.ThrowsAsync<SqlException>(() => connection.ExecuteAsync(
            "UPDATE PaymentPool.BankReceiptDiscrepancy SET AttachmentBase64=NULL, AttachmentContentType=NULL WHERE ImportId=@id AND LineNumber=2", new { id = import.Id }));
        Assert.Equal(51001, modification.Number);
        SqlException removal = await Assert.ThrowsAsync<SqlException>(() => connection.ExecuteAsync(
            "DELETE FROM PaymentPool.BankReceiptDiscrepancy WHERE ImportId=@id AND LineNumber=2", new { id = import.Id }));
        Assert.Equal(51001, removal.Number);

        // A subsequent reconciliation may clear the financial discrepancy but cannot erase its resolution evidence.
        import.Rows[0].ExclusionReasons.Clear();
        import.Rows[3].ExclusionReasons.Clear();
        await repo.Save(import, import.Version, default);
        Assert.False((await GetRow(2)).IsActive);
        Assert.True((await GetRow(2)).IsResolved);
        Assert.Equal(Convert.ToBase64String(png), (await service.BankReceiptDiscrepancyGetAttachmentAsync(import.Id, 2, userId, default))!.ImageBase64);
        await Assert.ThrowsAsync<BaseException>(() => service.BankReceiptDiscrepancyResolveAsync(import.Id, 5, "inactive", new MemoryStream(png), userId, default));
        Console.WriteLine("PASS: discrepancy resolution, image validation/round-trip, ownership, filters, concurrency, immutable audit, and preservation after reconciliation.");
    }
}
