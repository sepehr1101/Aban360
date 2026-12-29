using System.Reflection;
using Aban360.OldCalcPool.Domain.Features.Processing.Dto.Commands;
using Aban360.OldCalcPool.Domain.Features.Processing.Dto.Queries.Output;
using Aban360.OldCalcPool.Domain.Features.Rules.Dto.Queries;
using Xunit;

public sealed class ItemCalculatorTests
{
    private const string Start = "1405/04/01";
    private const string End = "1405/04/31";
    private static readonly Assembly Application = typeof(Aban360.OldCalcPool.Application.Features.Processing.Services.IBillGenerationService).Assembly;

    [Theory]
    [InlineData(0, 0, 0)]
    [InlineData(100, 200, 30)]
    [InlineData(1000, -400, 60)]
    public void TaxUsesSumOfTaxableItems(double first, double second, double expected)
    {
        double[] amounts = [first, second];
        Assert.Equal(expected, Invoke("TaxCalculator", "Calculate", amounts).Summation, 3);
        Assert.Equal(expected, Invoke("TaxCalculator", "CalculateDiscount", amounts).Summation, 3);
    }

    [Theory]
    [InlineData(20, 100_000, 0)]
    [InlineData(21, 100_000, 21_000)]
    [InlineData(30, 0, 0)]
    [InlineData(30, 100_000, 30_000)]
    public void YouthChargeRequiresWaterChargeAndAboveAllowance(double consumption, double water, double expected)
    {
        Assert.Equal(expected, Invoke("JavaniJamiatCalculator", "Calculate",
            Period(consumption: consumption), Customer(), water, consumption, 20).Summation);
    }

    [Theory]
    [InlineData("1404/12/01", "1404/12/25", 4, 8, 25_000)]
    [InlineData("1404/12/01", "1404/12/25", 4, 8, 25_001)]
    [InlineData("1404/12/01", "1404/12/25", 1, 8, 25_001)]
    [InlineData("1405/01/01", "1405/01/30", 4, 8, 25_001)]
    public void IndustrialLevyIsZeroEvenForPreviouslyChargeablePeriods(string start, string end, int usage, int branch, double monthly)
    {
        Assert.Equal(0d, Invoke("AvarezCalculator", "Calculate",
            Period(start, end, 10), Customer(usage, branch), monthly).Summation);
    }

    [Theory]
    [InlineData(10, 20_000, 0)]
    [InlineData(20, 40_000, 0)]
    [InlineData(30, 40_000, 40_000)]
    public void BudgetSeparatesConsumptionAtAndAboveAllowance(double consumption, double allowed, double disallowed)
    {
        TariffItemResult result = Invoke("BudgetCalculator", "Calculate", Period(consumption: consumption),
            Customer(), End, consumption, 20d, new ConsumptionInfo(Start, End, consumption, 30, consumption / 30, 1));
        Assert.Equal(allowed, result.Allowed);
        Assert.Equal(disallowed, result.Disallowed);
    }

    [Theory]
    [InlineData(25, 0)]
    [InlineData(26, 20_000)]
    [InlineData(40, 20_000)]
    public void HotSeasonWaterChargeHonorsDomesticThreshold(double consumption, double expected)
    {
        TariffItemResult result = Invoke("HotSeasonCalculator", "CalculateAb", 100_000d, Customer(), consumption,
            new TariffItemResult(100_000), Period(consumption: consumption), false, 1d);
        Assert.Equal(expected, result.Summation);
    }

    [Theory]
    [InlineData(6, 1, 80_000, 80_000)]
    [InlineData(6, 2, 80_000, 0)]
    [InlineData(1, 1, 80_000, 0)]
    [InlineData(6, 1, 0, 0)]
    public void WaterDiscountAfterCutoffRequiresEligibleHousehold(int branch, int households, double allowed, double expected)
    {
        CustomerInfoOutputDto customer = Customer(branch: branch);
        customer.HouseholdNumber = households;
        Assert.Equal(expected, Invoke("AbBahaCalculator", "CalculateDiscount", Period(), new ZaribGetDto(), false,
            30d, customer, new NerkhGetDto { Date2 = End }, 20, new TariffItemResult(allowed), 1).Summation);
    }

    [Theory]
    [InlineData("1405/02/01", "1405/02/31", 1, 1, 114_400)]
    [InlineData("1405/02/01", "1405/02/31", 2, 1, 228_800)]
    [InlineData("1405/02/01", "1405/02/31", 1, 4, 228_800)]
    [InlineData("1405/04/01", "1405/04/31", 1, 1, 0)]
    public void WaterSubscriptionUsesUnitsAndTariffPeriod(string start, string end, int units, int branch, double expected)
    {
        CustomerInfoOutputDto customer = Customer(branch: branch);
        customer.DomesticUnit = units;
        Assert.Equal(expected, Invoke("AbonmanCalculator", "CalculateAb", customer,
            new MeterInfoOutputDto { PreviousDateJalali = start }, end, Period(start, end), 0d, 0d).Summation, 3);
    }

    [Theory]
    [InlineData("FazelabCalculator", 100_000, 60_000)]
    [InlineData("FazelabCalculator", 0, 0)]
    [InlineData("FazelabCalculator", -1, 0)]
    [InlineData("AbonmanFazelabCalculator", 100_000, 60_000)]
    [InlineData("AbonmanFazelabCalculator", 0, 0)]
    [InlineData("AbonmanFazelabCalculator", -1, 0)]
    public void SewageDiscountAfterCutoffDependsOnWaterDiscount(string calculator, double waterDiscount, double expected)
    {
        CustomerInfoOutputDto customer = Customer(branch: 6);
        customer.HouseholdNumber = 1;
        Assert.Equal(expected, Invoke(calculator, "CalculateDiscount", new NerkhGetDto { Date2 = End },
            new TariffItemResult(60_000, 40_000), waterDiscount, 100_000d, customer, Period()).Summation);
    }

    [Theory]
    [InlineData(0, 100, 130, 30)]
    [InlineData(3, 130, 100, 30)]
    [InlineData(0, 100, 100, 0)]
    public void ConsumptionUsesReadingDirection(int state, int previous, int current, double expected)
    {
        Type type = Application.GetType(
            "Aban360.OldCalcPool.Application.Features.Processing.Helpers.ConsumptionCalculator", true)!;
        object calculator = Activator.CreateInstance(type, nonPublic: true)!;
        MeterInfoOutputDto meter = new()
        {
            PreviousDateJalali = Start,
            CurrentDateJalali = End,
            CounterStateCode = state,
            PreviousNumber = previous,
            CurrentNumber = current,
        };
        ConsumptionInfo result = (ConsumptionInfo)type.GetMethod("GetConsumptionInfo")!
            .Invoke(calculator, [meter, Customer()])!;
        Assert.Equal(expected, result.Consumption);
        Assert.Equal(30, result.Duration);
    }

    [Theory]
    [InlineData(true, 20, "1404/04/01", 5000)]
    [InlineData(true, 21, "1404/04/01", 0)]
    [InlineData(false, 20, "1404/04/01", 0)]
    [InlineData(true, 20, "1405/04/01", 0)]
    public void VirtualCapacityDiscountHonorsEligibilityLimitAndEndDate(
        bool isSpecial, double consumption, string start, double expected)
    {
        Type type = Application.GetType(
            "Aban360.OldCalcPool.Application.Features.Processing.Helpers.VirtualCapacityCalculator", true)!;
        CustomerInfoOutputDto customer = Customer(usage: 7);
        customer.IsSpecial = isSpecial;
        customer.ContractualCapacity = 10;
        string end = start[..8] + "31";
        double result = (double)type.GetMethod("CalculateDiscountByVirtualCapacity", BindingFlags.Static | BindingFlags.NonPublic)!
            .Invoke(null, [customer, consumption, 30, 5000d, Period(start, end, consumption)])!;
        Assert.Equal(expected, result);
    }

    [Theory]
    [InlineData("FazelabCalculator", false, 0, 0)]
    [InlineData("FazelabCalculator", false, 2, 70_000)]
    [InlineData("AbonmanFazelabCalculator", true, 0, 0)]
    [InlineData("AbonmanFazelabCalculator", true, 2, 100_000)]
    public void SewageChargeBeforeCutoffUsesConnectionStatusAndChargeType(
        string calculator, bool subscription, int sewageState, double expected)
    {
        const string start = "1405/02/16";
        const string end = "1405/03/15";
        CustomerInfoOutputDto customer = Customer();
        customer.SewageCalcState = sewageState;
        customer.SewageInstallationDateJalali = "1400/01/01";
        ConsumptionInfo consumption = new(start, end, 30, 30, 1, 1);
        TariffItemResult result = Invoke(calculator, "Calculate", consumption, new NerkhGetDto { Date2 = end },
            30d, 20, 1, new ZaribGetDto(), start, end, 30, customer, 100_000d, end,
            subscription, false, Period(start, end), new TariffItemResult(60_000, 40_000), Array.Empty<int>(), 0d);
        Assert.Equal(expected, result.Summation, 3);
    }

    [Theory]
    [InlineData("1234567890123", 30, false)]
    [InlineData("1179720112", 30, true)]
    [InlineData("1179720112", 0, false)]
    public void MontazeriSewageFormulaDoesNotReadNullableInputsOutsideItsEligibility(
        string billId, int duration, bool subscription)
    {
        CustomerInfoOutputDto customer = Customer();
        customer.BillId = billId;
        customer.SewageCalcState = 0;
        ConsumptionPartialInfo period = new(0, 0, 0, duration, default, default, Start, End, 20);
        TariffItemResult result = Invoke("FazelabCalculator", "Calculate",
            new ConsumptionInfo(Start, End, 0, 30, 0, 1), new NerkhGetDto { Date2 = End },
            null!, null!, 1, new ZaribGetDto(), Start, End, 30, customer, 0d, End,
            subscription, false, period, new TariffItemResult(), Array.Empty<int>(), 0d);
        Assert.Equal(0d, result.Summation);
    }

    [Fact]
    public void MontazeriSewageFormulaStillRunsForEligibleSubscriber()
    {
        CustomerInfoOutputDto customer = Customer();
        customer.BillId = "1179720112";
        customer.DomesticUnit = 1300;
        customer.SewageCalcState = 0;
        ConsumptionPartialInfo period = new(0, 0, 0, 30, default, default, Start, End, 20);
        ZaribGetDto coefficient = new() { Zb = 1, Zb1 = 1, Zb3 = 1 };
        TariffItemResult result = Invoke("FazelabCalculator", "Calculate",
            new ConsumptionInfo(Start, End, 0, 30, 0, 1), new NerkhGetDto { Date2 = End },
            0d, 20, 100, coefficient, Start, End, 30, customer, 0d, End,
            false, false, period, new TariffItemResult(), Array.Empty<int>(), 0d);
        // Preserve the existing special-case formula, including its excess component.
        Assert.Equal(469840d, result.Allowed, 3);
        Assert.Equal(-421500d, result.Disallowed, 3);
    }

    [Theory]
    [InlineData(0, 0, 0)]
    [InlineData(15, 1500, 0)]
    [InlineData(30, 2000, 2000)]
    public void WaterRateFormulaUsesSeparateAllowedAndExcessVolumes(double volume, double allowed, double excess)
    {
        NerkhGetDto rate = new() { Date2 = End, AllowedFormula = "L * 100", DisallowedFormula = "Q * 200" };
        TariffItemResult result = Invoke("AbBahaCalculator", "Calculate",
            new ConsumptionInfo(Start, End, volume, 30, volume / 30, 1), rate, new NerkhGetDto(),
            Customer(), new MeterInfoOutputDto(), new ZaribGetDto(), new AbAzadFormulaDto(),
            Period(consumption: volume), End, false, volume, 20, 1, Array.Empty<int>(), 0d);
        Assert.Equal(allowed, result.Allowed);
        Assert.Equal(excess, result.Disallowed);
    }

    [Theory]
    [InlineData(6, 100000, -40000, 60000)]
    [InlineData(7, 100000, -40000, 60000)]
    [InlineData(6, 100000, 20000, 100000)]
    [InlineData(7, 100000, 0, 100000)]
    [InlineData(7, 100000, -100000, 0)]
    [InlineData(1, 100000, -40000, 0)]
    [InlineData(6, 100000, -120000, 100000)]
    public void WaterDiscountIsCappedAtThePeriodChargeWithoutChangingSignedCharges(
        int branch, double allowed, double excess, double expected)
    {
        CustomerInfoOutputDto customer = Customer(branch: branch);
        customer.HouseholdNumber = 1;
        Assert.Equal(expected, Invoke("AbBahaCalculator", "CalculateDiscount", Period(), new ZaribGetDto(), false,
            30d, customer, new NerkhGetDto { Date2 = End }, 20, new TariffItemResult(allowed, excess), 1).Summation);
    }

    [Theory]
    [InlineData("FazelabCalculator", 1, 100000, 60000, 0, 100000)]
    [InlineData("FazelabCalculator", 1, 40000, 60000, 0, 40000)]
    [InlineData("FazelabCalculator", 6, 100000, 100000, -40000, 60000)]
    [InlineData("AbonmanFazelabCalculator", 1, 100000, 60000, 0, 100000)]
    [InlineData("AbonmanFazelabCalculator", 7, 100000, 100000, -40000, 60000)]
    [InlineData("FazelabCalculator", 6, 100000, 100000, -100000, 0)]
    public void SewageDiscountIsCappedOnlyInWelfareBranch(
        string calculator, int branch, double waterDiscount, double allowed, double excess, double expected)
    {
        CustomerInfoOutputDto customer = Customer(branch: branch);
        customer.HouseholdNumber = 1;
        TariffItemResult charge = new(allowed, excess);
        Assert.Equal(expected, Invoke(calculator, "CalculateDiscount", new NerkhGetDto { Date2 = End },
            charge, waterDiscount, charge.Summation, customer, Period()).Summation);
    }

    [Theory]
    [InlineData(6, 100000, -40000, 60000)]
    [InlineData(7, 100000, 20000, 100000)]
    [InlineData(6, 100000, -100000, 0)]
    [InlineData(3, 100000, -40000, 100000)]
    [InlineData(1, 100000, -40000, 100000)]
    [InlineData(7, 100000, -40000, 60000)]
    public void BudgetDiscountIsCappedOnlyForWelfare(int branch, double allowed, double excess, double expected)
    {
        Assert.Equal(expected, Invoke("BudgetCalculator", "CalculateDiscount", Period(), Customer(branch: branch),
            100000d, new TariffItemResult(allowed, excess)).Summation);
    }

    [Theory]
    [InlineData(100000, -40000, 100000)]
    [InlineData(100000, 20000, 100000)]
    [InlineData(100000, -100000, 100000)]
    public void SeasonalDiscountForOtherCustomersRetainsLegacyBehavior(double allowed, double excess, double expected)
    {
        Assert.Equal(expected, Invoke("HotSeasonCalculator", "CalculateDiscount", 10000d,
            new TariffItemResult(allowed, excess, 10), Customer(usage: 12), new TariffItemResult(100000), Period()).Summation);
    }

    [Theory]
    [InlineData(0, 100000)]
    [InlineData(-40000, 140000)]
    [InlineData(40000, 60000)]
    public void SubscriptionDiscountForOtherCustomersRetainsLegacyBehavior(double before1404, double expected)
    {
        const string start = "1403/12/15", end = "1404/01/15";
        CustomerInfoOutputDto customer = Customer(usage: 10);
        customer.ContractualCapacity = 100;
        ConsumptionInfo consumption = new(start, end, 30, 30, 1, 1);
        Assert.Equal(expected, Invoke("AbonmanCalculator", "CalculateDiscount", 10, 1, 100000d, 100000d,
            false, consumption, customer, Period(start, end), 100000d, new TariffItemResult(100000), 0d, before1404).Summation);
    }

    [Theory]
    [InlineData("1405/03/15", 6, 1, 60000)]
    [InlineData("1405/03/15", 7, 1, 60000)]
    [InlineData("1405/03/15", 1, 12, 100000)]
    [InlineData("1405/04/31", 1, 12, 100000)]
    public void WaterDiscountOnlyChangesExistingSocialServiceRules(string end, int branch, int usage, double expected)
    {
        CustomerInfoOutputDto customer = Customer(usage: usage, branch: branch);
        customer.HouseholdNumber = 1;
        string start = end == End ? Start : "1405/02/16";
        Assert.Equal(expected, Invoke("AbBahaCalculator", "CalculateDiscount", Period(start, end), new ZaribGetDto(), false,
            30d, customer, new NerkhGetDto { Date2 = end }, 20, new TariffItemResult(100000, -40000), 1).Summation);
    }

    [Theory]
    [InlineData("FazelabCalculator", 1)]
    [InlineData("AbonmanFazelabCalculator", 1)]
    public void ReligiousSewageDiscountIsUnchanged(string calculator, int branch)
    {
        TariffItemResult charge = new(100000, -40000);
        Assert.Equal(100000d, Invoke(calculator, "CalculateDiscount", new NerkhGetDto { Date2 = End },
            charge, 100000d, charge.Summation, Customer(usage: 12, branch: branch), Period()).Summation);
    }

    private static CustomerInfoOutputDto Customer(int usage = 1, int branch = 1) =>
        new() { ZoneId = 131420, UsageId = usage, BranchType = branch, DomesticUnit = 1 };

    private static ConsumptionPartialInfo Period(string start = Start, string end = End, double consumption = 30)
    {
        double allowed = Math.Min(consumption, 20);
        return new ConsumptionPartialInfo(consumption, allowed, consumption - allowed, 30, default, default, start, end, 20);
    }

    private static TariffItemResult Invoke(string calculator, string method, params object[] args)
    {
        Type type = Application.GetType($"Aban360.OldCalcPool.Application.Features.Processing.ItemCalculators.{calculator}", true)!;
        return (TariffItemResult)type.GetMethod(method)!.Invoke(Activator.CreateInstance(type, nonPublic: true), args)!;
    }
}
