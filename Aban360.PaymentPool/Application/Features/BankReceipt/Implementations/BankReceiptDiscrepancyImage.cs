using System.Drawing;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using Aban360.Common.Exceptions;
using Aban360.PaymentPool.Domain.Features.BankReceipt.Dto;

namespace Aban360.PaymentPool.Application.Features.BankReceipt.Implementations;

internal static class BankReceiptDiscrepancyImage
{
    internal static async Task<BankReceiptDiscrepancyAttachment> Read(Stream stream, CancellationToken cancellationToken)
    {
        using MemoryStream buffer = new();
        byte[] chunk = new byte[81920];
        int read;
        while ((read = await stream.ReadAsync(chunk.AsMemory(), cancellationToken)) != 0)
        {
            if (buffer.Length + read > BankReceiptDiscrepancyAttachment.MaxBytes)
                throw new BaseException("حجم تصویر مستند نباید بیشتر از ۵ مگابایت باشد.");
            buffer.Write(chunk, 0, read);
        }
        byte[] bytes = buffer.ToArray();
        string? mime = bytes.AsSpan().StartsWith(new byte[] { 137, 80, 78, 71, 13, 10, 26, 10 }) ? "image/png" :
            bytes.AsSpan().StartsWith(new byte[] { 255, 216, 255 }) ? "image/jpeg" : null;
        if (mime == null)
            throw new BaseException("فقط تصویر معتبر JPEG یا PNG قابل بارگذاری است.");
        if (!OperatingSystem.IsWindows())
            throw new PlatformNotSupportedException("Image validation requires Windows.");
        ValidateImage(bytes, mime);
        cancellationToken.ThrowIfCancellationRequested();
        return new(Convert.ToBase64String(bytes), mime);
    }

    [SupportedOSPlatform("windows")]
    private static void ValidateImage(byte[] bytes, string mime)
    {
        try
        {
            using MemoryStream input = new(bytes);
            using Image image = Image.FromStream(input, useEmbeddedColorManagement: false, validateImageData: true);
            Guid expected = mime == "image/png" ? ImageFormat.Png.Guid : ImageFormat.Jpeg.Guid;
            if (image.RawFormat.Guid != expected || image.Width <= 0 || image.Height <= 0 || (long)image.Width * image.Height > 25_000_000)
                throw new BaseException("قالب یا ابعاد تصویر مستند معتبر نیست.");
        }
        catch (Exception exception) when (exception is ArgumentException or OutOfMemoryException or ExternalException)
        {
            throw new BaseException("تصویر مستند قابل خواندن نیست.");
        }
    }
}
