using Aban360.Common.Extensions;
using Aban360.PaymentPool.Application.Features.BankReceipt.Implementations;
using Aban360.PaymentPool.Domain.Features.BankReceipt.Entities;
using Xunit;

public sealed class BankReceiptTankerBillIdTests
{
    private static readonly HashSet<(int ZoneSuffix, int CityCode)> Routes = [(9011, 173), (1112, 174)];

    [Theory]
    [InlineData("9901157617311")]
    [InlineData("9901157717316")]
    [InlineData("9901157817310")]
    public void ProvidedTankerBillIdsHaveValidStructure(string billId)
    {
        Assert.True(BankReceiptTankerBillId.TryGetRoute(billId, out (int ZoneSuffix, int CityCode) route));
        Assert.Equal((9011, 173), route);
        Assert.True(BankReceiptTankerBillId.IsValid(WaterRow(billId), Routes));
    }

    [Theory]
    [InlineData("000")]
    [InlineData("999")]
    public void AcceptsTheWholeWrappingVariabSequence(string sequence)
    {
        string billId = TransactionIdGenerator.GenerateBillId("91112" + sequence, "174");
        Assert.True(BankReceiptTankerBillId.IsValid(WaterRow(billId), Routes));
    }

    [Theory]
    [InlineData("99011576", "174")] // Both codes exist, but not together.
    [InlineData("91234576", "173")]
    [InlineData("99011576", "999")]
    [InlineData("99011576", "000")]
    [InlineData("89011576", "173")]
    [InlineData("9901157", "173")]
    public void DoesNotExemptOtherBillIds(string customerNumber, string cityCode)
    {
        string billId = TransactionIdGenerator.GenerateBillId(customerNumber, cityCode);
        Assert.False(BankReceiptTankerBillId.IsValid(WaterRow(billId), Routes));
    }

    [Fact]
    public void RequiresServiceCodeAndCheckDigitAndWaterPaymentType()
    {
        string wrongService = TransactionIdGenerator.AppendCheckDigit("990115761732");
        Assert.False(BankReceiptTankerBillId.IsValid(WaterRow(wrongService), Routes));
        Assert.False(BankReceiptTankerBillId.IsValid(WaterRow("9901157617312"), Routes));
        BankReceiptRow wrongPayment = WaterRow("9901157617311");
        wrongPayment.PaymentId = TransactionIdGenerator.GeneratePaymentId(123000, wrongPayment.BillId, "000");
        Assert.False(BankReceiptTankerBillId.IsValid(wrongPayment, Routes));
    }

    private static BankReceiptRow WaterRow(string billId) => new()
    {
        BillId = billId,
        PaymentId = TransactionIdGenerator.GeneratePaymentId(123000, billId, "100")
    };
}
