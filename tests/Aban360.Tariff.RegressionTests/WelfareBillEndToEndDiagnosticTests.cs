using System.Reflection;
using Aban360.OldCalcPool.Application.Features.Processing.Handlers.Commands.Contracts;
using Aban360.OldCalcPool.Domain.Features.Processing.Dto.Queries.Input;
using Aban360.OldCalcPool.Domain.Features.Processing.Dto.Queries.Output;
using Aban360.OldCalcPool.Domain.Features.Rules.Dto.Queries;
using Xunit;

// Real engine with deterministic synthetic tariff/customer query data, no production database access.
public sealed class WelfareBillEndToEndDiagnosticTests
{
    [Theory]
    [InlineData(7, 0, 0, 19)]
    [InlineData(6, 1, 0, 19)]
    [InlineData(7, 1, 0, 30)]
    [InlineData(6, 2, 0, 19)]
    [InlineData(7, 0, 2, 19)]
    [InlineData(6, 1, 2, 30)]
    [InlineData(1, 0, 0, 19)]
    [InlineData(7, 0, 0, 51)]
    [InlineData(6, 1, 2, 51)]
    [InlineData(1, 0, 2, 51)]
    public async Task AutumnCalculationWithActualEngine(int branch, int households, int sewage, int meterConsumption)
    {
        Type fixtureType = typeof(OldTariffEngineTests).GetNestedType("Fixture", BindingFlags.NonPublic)!;
        object fixture = Activator.CreateInstance(fixtureType, nonPublic: true)!;
        CustomerInfoOutputDto customer = (CustomerInfoOutputDto)fixtureType.GetProperty("Customer")!.GetValue(fixture)!;
        customer.BranchType = branch;
        customer.HouseholdNumber = households;
        customer.SewageCalcState = sewage;
        const string start = "1405/07/11", end = "1405/09/02";
        NerkhGetDto[] rates = [new() { Date1 = start, Date2 = end, AllowedFormula = "L * C", DisallowedFormula = "Q * (C + 100)", AllowedSewageFormula = "L * C / 2", DisallowedSewageFormula = "Q * (C + 100) / 2" }];
        fixtureType.GetProperty("Rates")!.SetValue(fixture, rates);
        IOldTariffEngine engine = (IOldTariffEngine)fixtureType.GetProperty("Engine")!.GetValue(fixture)!;
        AbBahaCalculationDetails bill = await engine.Handle(new MeterInfoByPreviousDataInputDto
        {
            BillId = customer.BillId, PreviousDateJalali = start, CurrentDateJalali = end,
            PreviousNumber = 3844, CurrentMeterNumber = 3844 + meterConsumption, CounterStateCode = 0,
        }, CancellationToken.None);
        double items = bill.AbBahaAmount + bill.FazelabAmount + bill.HotSeasonAbBahaAmount + bill.HotSeasonFazelabAmount
            + bill.AbonmanAbAmount + bill.AbonmanFazelabAmount + bill.MaliatAmount + bill.JavaniAmount + bill.SumBoodje + bill.AvarezAmount;
        Assert.Equal((double)meterConsumption, bill.Consumption);
        Assert.True(double.IsFinite(bill.SumItems));
        Assert.True(double.IsFinite(items));
        Assert.Equal(items, bill.SumItems, 6);
        Console.WriteLine($"ENGINE branch={branch}; HH={households}; sewage={sewage}; consumption={meterConsumption}; gross={bill.SumItemsBeforeDiscount}; off={bill.DiscountSum}; items={items}; SumItems={bill.SumItems}; diff={items-bill.SumItems}; youth={bill.JavaniAmount}; budget={bill.SumBoodje}; water={bill.AbBahaAmount}; sewageNet={bill.FazelabAmount}; tax={bill.MaliatAmount}");
    }
}

