using System.Drawing;
using System.Drawing.Imaging;
using Aban360.Common.Exceptions;
using Aban360.PaymentPool.Application.Features.BankReceipt.Implementations;
using Aban360.PaymentPool.Domain.Features.BankReceipt.Dto;
using Xunit;

public sealed class BankReceiptResolutionImageTests
{
    [Theory]
    [InlineData("image/png")]
    [InlineData("image/jpeg")]
    public async Task ValidImagesRemainByteIdentical(string mime)
    {
        using Bitmap bitmap = new(32, 32);
        using MemoryStream stream = new();
        bitmap.Save(stream, mime == "image/png" ? ImageFormat.Png : ImageFormat.Jpeg);
        byte[] expected = stream.ToArray();
        stream.Position = 0;
        BankReceiptDiscrepancyAttachment result = await BankReceiptDiscrepancyImage.Read(stream, default);
        Assert.Equal(mime, result.ContentType);
        Assert.Equal(Convert.ToBase64String(expected), result.ImageBase64);
    }

    [Fact]
    public async Task RejectsEmptyNonImageCorruptAndOversizedData()
    {
        foreach (byte[] bytes in new byte[][] { [], [1, 2, 3], [137, 80, 78, 71, 13, 10, 26, 10], new byte[BankReceiptDiscrepancyAttachment.MaxBytes + 1] })
        {
            using MemoryStream stream = new(bytes);
            await Assert.ThrowsAsync<BaseException>(() => BankReceiptDiscrepancyImage.Read(stream, default));
        }
    }
}
