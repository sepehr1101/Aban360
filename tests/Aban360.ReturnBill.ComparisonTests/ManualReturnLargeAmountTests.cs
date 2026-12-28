using System.Text.Json;
using Aban360.Common.ApplicationUser;
using Aban360.Common.Exceptions;
using Aban360.Common.Literals;
using Aban360.OldCalcPool.Application.Features.WaterReturn.Handlers.Commands.Contracts;
using Aban360.OldCalcPool.Application.Features.WaterReturn.Validations;
using Aban360.OldCalcPool.Domain.Features.WaterReturn.Dto.Queries;
using Xunit;

public sealed class ManualReturnLargeAmountTests
{
    [Theory]
    [InlineData(3, 0L, 4139000000L, 4139000000L)]
    [InlineData(3, 0L, 2147483647L, 2147483647L)]
    [InlineData(3, 0L, 2147483648L, 2147483648L)]
    [InlineData(3, 1500000000L, 1500000000L, 3000000000L)]
    [InlineData(4, 1500000000L, 4139000000L, 5639000000L)]
    [InlineData(3, 1000L, 2000L, 3000L)]
    public async Task PreviewPreservesAmounts(int returnType, long item1, long item2, long expected)
    {
        ReturnBillManualInputDto input = Parse(returnType, item1, item2);
        Assert.Equal(item1, input.Item1);
        Assert.Equal(item2, input.Item2);
        Assert.True(new ReturnBillManualValidator().Validate(input).IsValid);
        ComparisonFixture fixture = CreateFixture(expected);
        IReturnBillManualHandler handler = (IReturnBillManualHandler)fixture.Create("ReturnBillManualHandler");
        BillReturnManualOutputDto result = await handler.Handle(input, new AppUserManual(), CancellationToken.None);
        Assert.Equal(expected, result.Amount);
        Assert.Null(result.MinutesNumber);
    }

    [Theory]
    [InlineData(0L, 4139000000L)]
    [InlineData(1500000000L, 1500000000L)]
    public async Task LargeAmountsStillCannotExceedSelectedBills(long item1, long item2)
    {
        ReturnBillManualInputDto input = Parse(3, item1, item2);
        ComparisonFixture fixture = CreateFixture(item1 + item2 - 1);
        IReturnBillManualHandler handler = (IReturnBillManualHandler)fixture.Create("ReturnBillManualHandler");
        ReturnedBillException error = await Assert.ThrowsAsync<ReturnedBillException>(() =>
            handler.Handle(input, new AppUserManual(), CancellationToken.None));
        Assert.Equal(ExceptionLiterals.InvalidInputAmountGTBedBes, error.Message);
    }

    private static ReturnBillManualInputDto Parse(int returnType, long item1, long item2)
    {
        string payload = $$"""
            {
                "isConfirm": false, "returnType": {{returnType}}, "item1": {{item1}}, "item2": {{item2}},
                "item3": 0, "item4": 0, "item5": 0, "item6": 0, "item10": 0,
                "item11": 0, "item13": 0, "item14": 0, "item16": 0,
                "minutesNumber": "123", "billId": "4005227116311", "returnCauseId": 12,
                "fromDateJalali": "1405/03/21", "toDateJalali": "1405/08/30", "description": "test"
            }
            """;
        return JsonSerializer.Deserialize<ReturnBillManualInputDto>(payload, new JsonSerializerOptions(JsonSerializerDefaults.Web))!;
    }

    private static ComparisonFixture CreateFixture(long total)
    {
        ComparisonFixture fixture = new(false, 1);
        fixture.Customer.BillId = "4005227116311";
        fixture.Bills[0].PriDate = "1405/03/21";
        fixture.Bills[2].TodayDate = "1405/08/30";
        fixture.Bills[0].Baha = total;
        fixture.Bills[1].Baha = 0;
        fixture.Bills[2].Baha = 0;
        return fixture;
    }
}
