using System.Text.Json;
using Aban360.PaymentPool.Application.Features.BankReceipt.Services;
using Aban360.PaymentPool.Domain.Features.BankReceipt.Dto;
using Aban360.PaymentPool.Domain.Features.BankReceipt.Entities;
using Aban360.PaymentPool.Persistence.Features.BankReceipt.Contracts;
using Xunit;

public sealed class BankReceiptUploadDateTests
{
    [Theory]
    [InlineData(19, 59, 59, DateTimeKind.Unspecified, "1403/12/30 23:59:59")]
    [InlineData(20, 0, 0, DateTimeKind.Unspecified, "1404/01/01 00:00:00")]
    [InlineData(21, 12, 34, DateTimeKind.Utc, "1404/01/01 01:12:34")]
    public async Task FileListReturnsJalaliUploadDateTimeWithoutChangingUtc(int hour, int minute, int second,
        DateTimeKind kind, string expected)
    {
        DateTime uploadedAt = new(2025, 3, 20, hour, minute, second, kind);
        ListRepository repository = new(new BankReceiptFileListItemDto { UploadedAt = uploadedAt });
        BankReceiptService service = new(null!, null!, repository, null!, [], null!);

        IReadOnlyList<BankReceiptFileListItemDto> files = await service.BankReceiptFlowListAsync(Guid.NewGuid(), 1, 20, default);
        BankReceiptFileListItemDto file = Assert.Single(files);
        Assert.Equal(expected, file.UploadedAtJalali);
        Assert.Equal(uploadedAt, file.UploadedAt);
        Assert.Equal(kind, file.UploadedAt.Kind);
        using JsonDocument json = JsonDocument.Parse(JsonSerializer.Serialize(file, new JsonSerializerOptions(JsonSerializerDefaults.Web)));
        Assert.Equal(expected, json.RootElement.GetProperty("uploadedAtJalali").GetString());
        Assert.True(json.RootElement.TryGetProperty("uploadedAt", out _));
    }

    private sealed class ListRepository(BankReceiptFileListItemDto item) : IBankReceiptImportRepository
    {
        public Task<IReadOnlyList<BankReceiptFileListItemDto>> List(Guid userId, int page, int pageSize, CancellationToken cancellationToken)
            => Task.FromResult<IReadOnlyList<BankReceiptFileListItemDto>>([item]);
        public Task Create(BankReceiptImport import, CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task<BankReceiptImport> Get(Guid id, Guid userId, CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task Save(BankReceiptImport import, int expectedVersion, CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task<IReadOnlySet<string>> FindCommittedPayments(IEnumerable<BankReceiptRow> rows, CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task<int> Commit(BankReceiptImport import, int expectedVersion, CancellationToken cancellationToken) => throw new NotSupportedException();
    }
}
