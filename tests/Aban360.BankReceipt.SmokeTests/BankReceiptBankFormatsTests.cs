using System.Text;
using Aban360.Common.Extensions;
using Aban360.PaymentPool.Application.Features.BankReceipt.Implementations;
using Aban360.PaymentPool.Domain.Features.BankReceipt.Entities;
using Xunit;

public sealed class BankReceiptBankFormatsTests
{
    [Theory]
    [InlineData("SDT51003WA001.061", "19", "SDT", "061", 30)]
    [InlineData("SDT051003WA001.061", "19", "SDT", "061", 30)]
    [InlineData("KSH051003WA999.090", "16", "KSH", "000", 30)]
    [InlineData("TEJ.TOTAL.14051003.txt", "18", "TEJ", "163", 32)]
    [InlineData("Par14051003wa001.163", "54", "PAR", "057", 46)]
    [InlineData("SMN14051003WA279.t037", "56", "SMN", "000", 46)]
    [InlineData("CTY14051003WA257.057", "61", "", "057", 46)]
    [InlineData("DAY14051003WA662.061", "66", "", "061", 46)]
    [InlineData("MSK14051003WA218_26.163", "14", "MSK", "163", 46)]
    [InlineData("SDT14051003WA001.061", "19", "SDT", "061", 46)]
    [InlineData("KSH14051003WA001.090", "16", "KSH", "090", 46)]
    [InlineData("TEJ14051003WA001.163", "18", "TEJ", "163", 46)]
    [InlineData("QMB14051003057WA282.057", "60", "QMB", "057", 46)]
    [InlineData("QMB14051003057WA282.057", "60", "", "057", 46)]
    [InlineData("QMB14051003WA282.057", "60", "QMB", "057", 46)]
    [InlineData("QMB14051003061WA282.061", "60", "QMB", "061", 46)]
    public void SupportedFormatsPreservePaymentFields(string filename, string bank, string prefix, string subsidiary, int headerLength)
    {
        BankReceiptImport import = Parse(filename, bank, prefix, CreateFile(bank, subsidiary, headerLength));
        Assert.Empty(import.Issues);
        BankReceiptRow row = Assert.Single(import.Rows);
        Assert.Empty(row.Issues);
        Assert.Equal(123000L, import.Header!.Amount);
        Assert.Equal(1, import.Header.RecordCount);
        Assert.Equal("14051003", import.Header.SendDate);
        Assert.Equal("14051003", row.PayDate);
        Assert.Equal("000001", row.BranchCode);
        Assert.Equal("123456", row.ReferenceCode);
        Assert.Equal(123000L, row.Amount);
        Assert.Equal(headerLength == 30 ? 46 : 48, row.RawData.Length);
    }

    [Theory]
    [InlineData("Par14051003wa001.163", "54", "PAR", "058", 46, "SubUtilityCode")]
    [InlineData("SMN14051003WA279.t037", "56", "SMN", "057", 46, "SubUtilityCode")]
    [InlineData("KSH051003WA999.091", "16", "KSH", "000", 30, "SubUtilityCode")]
    [InlineData("KSH14051003WA999.090", "16", "KSH", "000", 46, "SubUtilityCode")]
    [InlineData("TEJ.TOTAL.14051003.txt", "18", "TEJ", "057", 32, "SubUtilityCode")]
    [InlineData("MLI14051003WA001.163", "17", "MLI", "057", 46, "SubUtilityCode")]
    [InlineData("SDT51004WA001.061", "19", "SDT", "061", 30, "FileSendDate")]
    [InlineData("MLI051003WA999.090", "17", "MLI", "090", 30, "Header")]
    [InlineData("MLI14051003WA218_26.163", "17", "MLI", "163", 46, "FileName")]
    [InlineData("CTY14051003WA257.057", "61", "WRG", "057", 46, "BankIdentifier")]
    [InlineData("QMB14051003058WA282.057", "60", "QMB", "057", 46, "SubUtilityCode")]
    [InlineData("QMB14051003057WA282.058", "60", "QMB", "057", 46, "SubUtilityCode")]
    [InlineData("QMB14051003057WA282.057", "60", "QMB", "058", 46, "SubUtilityCode")]
    [InlineData("QMB14051004057WA282.057", "60", "QMB", "057", 46, "FileSendDate")]
    [InlineData("EQN14051003057WA282.057", "55", "EQN", "057", 46, "FileName")]
    [InlineData("QMB14051003057WA282.057", "60", "WRG", "057", 46, "BankIdentifier")]
    public void ExceptionsCannotBeUsedForOtherBanksOrCodes(string filename, string bank, string prefix, string subsidiary, int headerLength, string issue)
    {
        BankReceiptImport import = Parse(filename, bank, prefix, CreateFile(bank, subsidiary, headerLength));
        Assert.Contains(import.Issues, i => i.Code == issue);
        Assert.True(import.HasBlockingFileIssues);
    }

    [Fact]
    public void LegacyAndStandardUseSamePaymentHashAndKeepRawLine()
    {
        BankReceiptImport legacy = Parse("SDT51003WA001.061", "19", "SDT", CreateFile("19", "061", 30));
        BankReceiptImport standard = Parse("SDT14051003WA001.061", "19", "SDT", CreateFile("19", "061", 46));
        Assert.Empty(legacy.Issues);
        Assert.Empty(standard.Issues);
        Assert.Equal(standard.Rows.Single().Hash, legacy.Rows.Single().Hash);
        Assert.Equal(46, legacy.Rows.Single().RawData.Length);
    }

    [Theory]
    [InlineData("SDT51003WA001.061", "19", "SDT", "061", 30)]
    [InlineData("TEJ.TOTAL.14051003.txt", "18", "TEJ", "163", 32)]
    public void AmountCountAndRowValidationRemainActive(string filename, string bank, string prefix, string subsidiary, int headerLength)
    {
        string content = CreateFile(bank, subsidiary, headerLength, 124, 2);
        BankReceiptImport import = Parse(filename, bank, prefix, content);
        Assert.Contains(import.Issues, i => i.Code == "Total");
        Assert.Contains(import.Issues, i => i.Code == "Count");
        string row = content.Split('\n')[1];
        BankReceiptImport repeated = Parse(filename, bank, prefix, content + row + "\n");
        Assert.Contains(repeated.Rows[1].Issues, i => i.Code == "DuplicateRow");
        BankReceiptImport malformed = Parse(filename, bank, prefix, content + "123\n");
        Assert.Contains(malformed.Issues, i => i.Code == "RowStructure" && i.LineNumber == 3);
    }

    internal static BankReceiptImport Parse(string filename, string bank, string prefix, string content)
    {
        BankReceiptImport import = new() { FileName = filename, Content = Encoding.ASCII.GetBytes(content) };
        new BankReceiptParser().Parse(import, bank, prefix);
        return import;
    }

    private static string CreateFile(string bank, string subsidiary, int headerLength, int amount = 123, int count = 1)
    {
        string date = headerLength == 30 ? "051003" : "14051003";
        string bill = TransactionIdGenerator.GenerateBillId("123456", "091");
        string payment = TransactionIdGenerator.GeneratePaymentId(123000, bill);
        string header = "1" + subsidiary + bank + date + amount.ToString(headerLength == 46 ? "D20" : "D10") + count.ToString(headerLength == 46 ? "D12" : "D8");
        return header + "\n00000159" + date + bill.PadLeft(13, '0') + payment.PadLeft(13, '0') + "123456\n";
    }
}
