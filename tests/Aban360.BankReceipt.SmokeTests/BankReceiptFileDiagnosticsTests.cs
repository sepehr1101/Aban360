using System.Text;
using Aban360.Common.Exceptions;
using Aban360.Common.Extensions;
using Aban360.PaymentPool.Application.Features.BankReceipt.Implementations;
using Aban360.PaymentPool.Application.Features.BankReceipt.Services;
using Xunit;

public sealed class BankReceiptFileDiagnosticsTests
{
    [Fact]
    public async Task SubsidiaryMismatchReportsHeaderLineAndBothCodes()
    {
        string content = CreateFile("10575414051004");
        BaseException error = await UploadRejected("Par14051004wa001.164", "54", "PAR", content);
        Assert.Contains("سطر 1", error.Message);
        Assert.Contains("164", error.Message);
        Assert.Contains("057", error.Message);
        Assert.Contains("Par14051004wa001.164", error.Message);
    }

    [Fact]
    public async Task OldExportFormatReportsDateAndHeaderLengths()
    {
        BaseException error = await UploadRejected("SDT1003WA001.061", "19", "SDT", "106119051003000888415200000758\n");
        Assert.Contains("1003", error.Message);
        Assert.Contains("4 رقم", error.Message);
        Assert.Contains("SDT050101WA001.091", error.Message);
    }

    [Fact]
    public async Task SamanFormatReportsNonNumericSuffix()
    {
        BaseException error = await UploadRejected("SMN14051003WA279.t038", "56", "SMN", CreateFile("10005614051003"));
        Assert.Contains("پسوند «t038»", error.Message);
        Assert.Contains("SMN14050101WA001.091", error.Message);
    }

    private static async Task<BaseException> UploadRejected(string fileName, string bankCode, string prefix, string content)
    {
        MemoryRepository repository = new();
        BankReceiptService service = new(null!, new Banks(bankCode, prefix), repository, new BankReceiptParser(), [], null!);
        using MemoryStream stream = new(Encoding.ASCII.GetBytes(content));
        BaseException error = await Assert.ThrowsAsync<BaseException>(() => service.BankReceiptFlowUploadAsync(stream, fileName, 1, Guid.NewGuid(), "tester", default));
        Assert.Equal(0, repository.CreatedCount);
        return error;
    }

    private static string CreateFile(string headerPrefix)
    {
        string billId = TransactionIdGenerator.GenerateBillId("123456", "091");
        string paymentId = TransactionIdGenerator.GeneratePaymentId(123000, billId);
        return headerPrefix + "00000000000000000123" + "000000000001\n" +
            "00000159" + headerPrefix[6..] + billId.PadLeft(13, '0') + paymentId.PadLeft(13, '0') + "123456\n";
    }
}
