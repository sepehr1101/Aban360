using System.Globalization;
using System.Reflection;
using Aban360.ClaimPool.Domain.Constants;
using Aban360.Common.Exceptions;
using Aban360.Common.Literals;
using Aban360.OldCalcPool.Application.Features.Processing.Handlers.Commands.Contracts;
using Aban360.OldCalcPool.Domain.Features.Processing.Dto.Queries.Input;
using Aban360.OldCalcPool.Domain.Features.Processing.Dto.Queries.Output;
using Aban360.OldCalcPool.Domain.Features.Rules.Dto.Queries;
using Xunit;

public sealed class OldTariffEngineTests
{
    [Fact]
    public async Task DiagnosticFirstReadingFromZeroSerializesNormally()
    {
        Fixture fixture = new();
        AbBahaCalculationDetails bill = await fixture.Engine.Handle(Reading(0, 30), CancellationToken.None);
        Assert.Equal(30d, bill.Consumption);
        Assert.True(double.IsFinite(bill.SumItems));
        System.Text.Json.JsonSerializer.Serialize(new NewBillOutputDto { AbBahaCalculationDetail = bill, PreviousBillsInfo = [], PreviousMeterNumber = 0 });
    }

    [Theory]
    [InlineData(0, true, 1, true)]
    [InlineData(100, true, 1, true)]
    [InlineData(0, false, 1, false)]
    [InlineData(0, true, 0, false)]
    public async Task DiagnosticReadingWhenPreviousTariffEndsOnStartingDate(int previousNumber, bool includeEmptyRatePeriod, int sewageState, bool expectNonFinite)
    {
        const string previousDate = "1405/03/15";
        const string currentDate = "1405/04/15";
        Fixture fixture = new();
        fixture.Customer.SewageCalcState = sewageState;
        fixture.Customer.SewageInstallationDateJalali = "1405/03/01";
        fixture.Customer.WaterInstallationDateJalali = previousDate;
        fixture.Rates =
        [
            new() { Date1 = "1405/03/01", Date2 = previousDate, Vaj = "100" },
            new() { Date1 = previousDate, Date2 = currentDate, AllowedFormula = "L * C", DisallowedFormula = "Q * C", AllowedSewageFormula = "L * C / 2", DisallowedSewageFormula = "Q * C / 2" }
        ];
        if (!includeEmptyRatePeriod)
        {
            fixture.Rates = fixture.Rates.Skip(1).ToArray();
        }

        AbBahaCalculationDetails bill = await fixture.Engine.Handle(Reading(previousNumber, previousNumber + 30) with { PreviousDateJalali = previousDate, CurrentDateJalali = currentDate }, CancellationToken.None);
        Assert.Equal(30d, bill.Consumption);
        Assert.True(bill.Duration > 0);
        NewBillOutputDto output = new() { AbBahaCalculationDetail = bill, PreviousBillsInfo = [], PreviousMeterNumber = previousNumber };
        if (expectNonFinite)
        {
            Assert.True(double.IsNaN(bill.FazelabAmount));
            ArgumentException exception = Assert.Throws<ArgumentException>(() => System.Text.Json.JsonSerializer.Serialize(output));
            Assert.Contains("infinity", exception.Message, StringComparison.OrdinalIgnoreCase);
        }
        else
        {
            Assert.True(double.IsFinite(bill.FazelabAmount));
            Assert.True(double.IsFinite(bill.SumItems));
            System.Text.Json.JsonSerializer.Serialize(output);
        }
    }

    [Fact]
    public async Task DiagnosticFirstReadingOnInstallationDateRejectsZeroOverallDuration()
    {
        Fixture fixture = new();
        await Assert.ThrowsAsync<InvalidBillIdException>(() => fixture.Engine.Handle(
            Reading(0, 30) with { CurrentDateJalali = Start }, CancellationToken.None));
        Assert.Empty(fixture.RateRequests);
    }

    private const string BillId = "1234567890123";
    private const string Start = "1405/04/01";
    private const string Split = "1405/04/16";
    private const string End = "1405/04/31";
    private const int ZoneId = 131420;
    private const int CustomerNumber = 123;

    public enum CalculationInput
    {
        StoredReadings,
        SuppliedReadings,
        ImaginarySubscriber,
        SuppliedMonthlyAverage,
        LastBillMonthlyAverage
    }

    [Theory]
    [InlineData(CalculationInput.StoredReadings)]
    [InlineData(CalculationInput.SuppliedReadings)]
    [InlineData(CalculationInput.ImaginarySubscriber)]
    [InlineData(CalculationInput.SuppliedMonthlyAverage)]
    [InlineData(CalculationInput.LastBillMonthlyAverage)]
    public async Task AllEntryPointsProduceTheSameBillAcrossTwoRatePeriods(CalculationInput input)
    {
        Fixture fixture = new();
        AbBahaCalculationDetails bill = await fixture.Calculate(input);

        Assert.Equal(30, bill.Duration);
        Assert.Equal(30d, bill.Consumption);
        Assert.Equal(30d, bill.MonthlyConsumption);
        Assert.Equal(1d, bill.DailyConsumption);
        Assert.Equal(new NerkhByConsumptionInputDto(ZoneId, 1, Start, End, 30), Assert.Single(fixture.RateRequests));
        Assert.Equal(new[] { (Start, Split), (Split, End) }, fixture.CoefficientRequests);
        Assert.Equal(new[] { 2_000d, 5_000d }, bill.Nerkh.Select(rate => double.Parse(rate.CalcVaj!, CultureInfo.CurrentCulture)));
        Assert.Equal(input == CalculationInput.ImaginarySubscriber ? 0 : 1, fixture.CustomerLookups);
        Assert.Equal(input == CalculationInput.StoredReadings ? 1 : 0, fixture.MeterLookups);
        Assert.Equal(input == CalculationInput.LastBillMonthlyAverage ? 1 : 0, fixture.LastBillLookups);

        Assert.Equal(7_000d, bill.AbBahaAmount);
        Assert.Equal(3_500d, bill.FazelabAmount);
        Assert.Equal(1_400d, bill.HotSeasonAbBahaAmount);
        Assert.Equal(700d, bill.HotSeasonFazelabAmount);
        Assert.Equal(40_000d, bill.BoodjePart1Amount);
        Assert.Equal(40_000d, bill.BoodjePart2Amount);
        Assert.Equal(80_000d, bill.SumBoodje);
        Assert.Equal(30_000d, bill.JavaniAmount);
        Assert.Equal(9_260d, bill.MaliatAmount);
        Assert.Equal(0d, bill.AbonmanAbAmount);
        Assert.Equal(0d, bill.AbonmanFazelabAmount);
        Assert.Equal(0d, bill.DiscountSum);
        Assert.Equal(131_860d, bill.SumItemsBeforeDiscount);
        Assert.Equal(131_860d, bill.SumItems);
    }

    [Fact]
    public async Task WelfareDiscountReducesEligibleItemsAndTheirTax()
    {
        Fixture fixture = new();
        fixture.Customer.BranchType = (int)BranchTypeEnum.Behzisti;
        fixture.Customer.HouseholdNumber = 1;

        AbBahaCalculationDetails bill = await fixture.Calculate(CalculationInput.SuppliedReadings);

        Assert.Equal(4_000d, bill.AbBahaDiscount);
        Assert.Equal(2_000d, bill.FazelabDiscount);
        Assert.Equal(40_000d, bill.BoodjeDiscount);
        Assert.Equal(4_600d, bill.MaliatDiscount);
        Assert.Equal(0d, bill.HotSeasonDiscount);
        Assert.Equal(0d, bill.HotSeasonFazelabDiscount);
        Assert.Equal(0d, bill.JavaniDiscount);
        Assert.Equal(3_000d, bill.AbBahaAmount);
        Assert.Equal(1_500d, bill.FazelabAmount);
        Assert.Equal(40_000d, bill.SumBoodje);
        Assert.Equal(30_000d, bill.JavaniAmount);
        Assert.Equal(4_660d, bill.MaliatAmount);
        Assert.Equal(50_600d, bill.DiscountSum);
        Assert.Equal(131_860d, bill.SumItemsBeforeDiscount);
        Assert.Equal(81_260d, bill.SumItems);
    }

    [Theory]
    [InlineData("1405/02/16", "1405/03/15", 1_500, 114_400)]
    [InlineData("1405/02/17", "1405/03/16", 3_000, 110_587)]
    public async Task TariffEndDateSelectsWaterFormulaAndCapsSubscriptionDays(
        string previousDate, string currentDate, double water, double subscription)
    {
        Fixture fixture = new();
        fixture.Customer.SewageCalcState = 0;
        fixture.Rates = [new NerkhGetDto
        {
            Date1 = previousDate, Date2 = currentDate, Vaj = "100",
            AllowedFormula = "S * 150", DisallowedFormula = "0"
        }];

        AbBahaCalculationDetails bill = await fixture.Engine.Handle(
            Reading(100, 115) with { PreviousDateJalali = previousDate, CurrentDateJalali = currentDate },
            CancellationToken.None);

        Assert.Equal(30, bill.Duration);
        Assert.Equal(15d, bill.Consumption);
        Assert.Equal(water, bill.AbBahaAmount);
        Assert.Equal(subscription, bill.AbonmanAbAmount);
        Assert.Equal(0d, bill.FazelabAmount);
        Assert.Equal(0d, bill.AbonmanFazelabAmount);
        Assert.Equal(30_000d, bill.SumBoodje);
    }

    [Fact]
    public async Task OneBillCanIncludeBothFormulasAcrossTheTariffCutoff()
    {
        const string previousDate = "1405/03/01";
        const string cutoff = "1405/03/15";
        const string currentDate = "1405/03/31";
        Fixture fixture = new();
        fixture.Customer.SewageCalcState = 0;
        fixture.Rates =
        [
            new() { Date1 = previousDate, Date2 = cutoff, Vaj = "100" },
            new() { Date1 = cutoff, Date2 = currentDate, AllowedFormula = "L * 200", DisallowedFormula = "0" }
        ];

        AbBahaCalculationDetails bill = await fixture.Engine.Handle(
            Reading(100, 115) with { PreviousDateJalali = previousDate, CurrentDateJalali = currentDate },
            CancellationToken.None);

        Assert.Equal(30, bill.Duration);
        Assert.Equal(new[] { 700d, 1_600d }, bill.Nerkh.Select(rate => double.Parse(rate.CalcVaj!, CultureInfo.CurrentCulture)));
        Assert.Equal(2_300d, bill.AbBahaAmount);
        Assert.Equal(53_387d, bill.AbonmanAbAmount);
        Assert.Equal(30_000d, bill.SumBoodje);
        Assert.Equal(8_569d, bill.MaliatAmount);
        Assert.Equal(94_256d, bill.SumItems);
    }

    [Fact]
    public async Task HistoricalBillUsesHistoricalRateAndHasNoBudgetChargeBefore1404()
    {
        const string previousDate = "1403/12/01";
        const string currentDate = "1403/12/30";
        Fixture fixture = new();
        fixture.Customer.SewageCalcState = 0;
        fixture.Rates = [new NerkhGetDto { Date1 = previousDate, Date2 = currentDate, Vaj = "100" }];
        fixture.HistoricalRateFormula = "200";

        AbBahaCalculationDetails bill = await fixture.Engine.Handle(
            Reading(100, 110) with { PreviousDateJalali = previousDate, CurrentDateJalali = currentDate },
            CancellationToken.None);

        Assert.Equal(29, bill.Duration);
        Assert.Equal(2_000d, bill.AbBahaAmount);
        Assert.Equal(0d, bill.SumBoodje);
    }

    [Theory]
    [InlineData(null, 100, 100, 0, 0, 0)]
    [InlineData(3, 130, 100, 30, 7_000, 131_860)]
    [InlineData(5, 990, 6, 15, 3_000, 37_950)]
    public async Task MeterStateControlsConsumedVolumeAndBill(
        int? meterState, int previousNumber, int currentNumber, double consumption, double water, double payable)
    {
        Fixture fixture = new();

        AbBahaCalculationDetails bill = await fixture.Engine.Handle(
            Reading(previousNumber, currentNumber) with { CounterStateCode = meterState }, CancellationToken.None);

        Assert.Equal(consumption, bill.Consumption);
        Assert.Equal(consumption, Assert.Single(fixture.RateRequests).AverageConsumption);
        Assert.Equal(water, bill.AbBahaAmount);
        Assert.Equal(payable, bill.SumItems);
    }

    [Theory]
    [InlineData(1, 1, 4, 2, 0, null, 2)]
    [InlineData(1, 1, 4, 2, 3, "1405/04/31", 3)]
    [InlineData(1, 1, 4, 2, 3, "1404/04/20", 2)]
    [InlineData(1, 1, 4, 2, 3, "1405/05/01", 2)]
    [InlineData(1, 1, 1, 1, 0, null, 1)]
    [InlineData(1, 4, 4, 2, 0, null, 4)]
    [InlineData(25, 1, 4, 2, 0, null, 6)]
    [InlineData(2, 1, 4, 2, 0, null, 1)]
    public async Task RateLookupUsesMonthlyAverageForApplicableUnits(
        int usage, int branch, int domesticUnits, int emptyUnits, int households, string? householdDate, int divisor)
    {
        Fixture fixture = new();
        fixture.Customer.UsageId = usage;
        fixture.Customer.BranchType = branch;
        fixture.Customer.DomesticUnit = domesticUnits;
        fixture.Customer.EmptyUnit = emptyUnits;
        fixture.Customer.OtherUnit = 2;
        fixture.Customer.HouseholdNumber = households;
        fixture.Customer.HouseholdDate = householdDate;
        fixture.Customer.ContractualCapacity = 20;
        fixture.Customer.SewageCalcState = 0;

        AbBahaCalculationDetails bill = await fixture.Engine.Handle(Reading(100, 160), CancellationToken.None);

        Assert.Equal(60d, bill.Consumption);
        Assert.Equal(2d / divisor, bill.DailyConsumption, 8);
        Assert.Equal(60d / divisor, bill.MonthlyConsumption, 8);
        NerkhByConsumptionInputDto request = Assert.Single(fixture.RateRequests);
        Assert.Equal(usage, request.UsageId);
        Assert.Equal(60d / divisor, request.AverageConsumption, 8);
    }

    [Theory]
    [InlineData(0, "1400/01/01", null, 0)]
    [InlineData(2, "1400/01/01", "1405/05/01", 0)]
    [InlineData(2, "1405/05/01", null, 0)]
    [InlineData(2, "1400/01/01", null, 3_000)]
    [InlineData(2, Split, null, 1_500)]
    [InlineData(1, Split, null, 1_500)]
    public async Task SewageRateUsesConnectedDaysAndRespectsRegistrationDate(
        int sewageState, string installationDate, string? registrationDate, double sewage)
    {
        Fixture fixture = new();
        fixture.Customer.SewageCalcState = sewageState;
        fixture.Customer.SewageInstallationDateJalali = installationDate;
        fixture.Customer.SewageRegisterDate = registrationDate;
        fixture.Rates = [new NerkhGetDto
        {
            Date1 = Start, Date2 = End, AllowedFormula = "L * 200", DisallowedFormula = "Q * 400",
            AllowedSewageFormula = "D * 100", DisallowedSewageFormula = "0"
        }];

        AbBahaCalculationDetails bill = await fixture.Engine.Handle(Reading(100, 115), CancellationToken.None);

        Assert.Equal(3_000d, bill.AbBahaAmount);
        Assert.Equal(sewage, bill.FazelabAmount);
        Assert.Equal(30_000d, bill.SumBoodje);
        Assert.Equal((33_000d + sewage) / 10, bill.MaliatAmount);
        Assert.Equal(36_300d + sewage * 1.1, bill.SumItems, 6);
    }

    [Theory]
    [InlineData(131420, 6_000)]
    [InlineData(141800, 4_950)]
    [InlineData(144411, 6_000)]
    public async Task WaterFormulaAppliesZoneCoefficientAndRuralModifiers(int zone, double water)
    {
        Fixture fixture = new();
        fixture.Customer.ZoneId = zone;
        fixture.Customer.SewageCalcState = 0;
        fixture.ZoneCoefficients = new ZaribGetDto { Zb4 = 2, Zb5 = 4, Zarib_baha = 3 };
        fixture.Rates = [new NerkhGetDto
        {
            Date1 = Start, Date2 = End, AllowedFormula = "L * C * K", DisallowedFormula = "Q * C * K"
        }];

        AbBahaCalculationDetails bill = await fixture.Calculate(CalculationInput.SuppliedReadings);

        Assert.Equal(zone, Assert.Single(fixture.RateRequests).ZoneId);
        Assert.Equal(water, bill.AbBahaAmount);
    }

    [Fact]
    public async Task EngineRoundsWaterAndTaxAfterAddingBothRatePeriods()
    {
        Fixture fixture = new();
        fixture.Customer.SewageCalcState = 0;
        foreach (NerkhGetDto rate in fixture.Rates)
        {
            rate.AllowedFormula = "L * 11.25";
            rate.DisallowedFormula = "0";
        }

        AbBahaCalculationDetails bill = await fixture.Engine.Handle(Reading(100, 115), CancellationToken.None);

        // Each period contributes 84.375 in water charges and 1,508.4375 in tax.
        Assert.Equal(169d, bill.AbBahaAmount);
        Assert.Equal(3_017d, bill.MaliatAmount);
        Assert.Equal(33_186d, bill.SumItems);
    }

    [Theory]
    [InlineData("1405/04/01")]
    [InlineData("1405/03/31")]
    public async Task NonPositiveReadingPeriodIsRejectedBeforeTariffLookup(string currentDate)
    {
        Fixture fixture = new();

        await Assert.ThrowsAsync<InvalidBillIdException>(() => fixture.Engine.Handle(
            Reading(100, 130) with { CurrentDateJalali = currentDate }, CancellationToken.None));

        Assert.Empty(fixture.RateRequests);
        Assert.Empty(fixture.CoefficientRequests);
    }

    [Theory]
    [InlineData(4, false)]
    [InlineData(7, false)]
    [InlineData(8, false)]
    [InlineData(9, false)]
    [InlineData(10, false)]
    [InlineData(3, true)]
    [InlineData(5, true)]
    public async Task UnbillableStatusOrConflictingReadingIsRejectedBeforeCustomerLookup(int meterState, bool conflicts)
    {
        Fixture fixture = new();

        TariffCalcException error = await Assert.ThrowsAsync<TariffCalcException>(() => fixture.Engine.Handle(
            Reading(100, 130) with { CounterStateCode = meterState }, CancellationToken.None));

        Assert.Equal(conflicts ? ExceptionLiterals.ConfilictBetweenCounterNumberAndCounteState
            : ExceptionLiterals.IncalculableWithCounterStateCode, error.Message);
        Assert.Equal(0, fixture.CustomerLookups);
        Assert.Empty(fixture.RateRequests);
    }

    // Synthetic tariff periods with an allowed amount higher than the actual charge in one period.
    [Theory]
    [InlineData(6, false)]
    [InlineData(6, true)]
    [InlineData(7, false)]
    [InlineData(7, true)]
    public async Task WelfareOverdiscountIsCappedBeforeAccumulatingMultipleRates(int branch, bool firstPeriodExceedsCharge)
    {
        const string previousDate = "1405/07/01", splitDate = "1405/08/01", currentDate = "1405/09/01";
        Fixture fixture = new();
        fixture.Customer.BranchType = branch;
        fixture.Customer.HouseholdNumber = 1;
        fixture.Customer.SewageCalcState = 0;
        fixture.Rates =
        [
            new() { Date1 = previousDate, Date2 = splitDate, AllowedFormula = "100000.0",
                DisallowedFormula = firstPeriodExceedsCharge ? "-50000.0" : "0.0" },
            new() { Date1 = splitDate, Date2 = currentDate, AllowedFormula = "100000.0",
                DisallowedFormula = firstPeriodExceedsCharge ? "0.0" : "-50000.0" }
        ];

        AbBahaCalculationDetails bill = await fixture.Engine.Handle(
            Reading(100, 160) with { PreviousDateJalali = previousDate, CurrentDateJalali = currentDate }, CancellationToken.None);

        Assert.Equal(150000d, bill.AbBahaDiscount);
        Assert.Equal(0d, bill.AbBahaAmount);
        Assert.True(bill.DiscountSum <= bill.SumItemsBeforeDiscount);
        double netItems = bill.AbBahaAmount + bill.FazelabAmount + bill.HotSeasonAbBahaAmount
            + bill.HotSeasonFazelabAmount + bill.AbonmanAbAmount + bill.AbonmanFazelabAmount
            + bill.SumBoodje + bill.AvarezAmount + bill.JavaniAmount + bill.MaliatAmount;
        Assert.Equal(netItems, bill.SumItems, 6);
    }

    private static MeterInfoByPreviousDataInputDto Reading(int previous, int current) => new()
    {
        BillId = BillId,
        PreviousDateJalali = Start,
        CurrentDateJalali = End,
        PreviousNumber = previous,
        CurrentMeterNumber = current
    };

    private sealed class Fixture
    {
        public CustomerInfoOutputDto Customer { get; } = new()
        {
            BillId = BillId,
            ZoneId = ZoneId,
            Radif = CustomerNumber,
            UsageId = 1,
            BranchType = 1,
            DomesticUnit = 1,
            SewageCalcState = 2,
            SewageInstallationDateJalali = "1400/01/01",
            ReadingNumber = ""
        };
        public NerkhGetDto[] Rates { get; set; } =
        [
            new() { Date1 = Start, Date2 = Split, AllowedFormula = "L * C", DisallowedFormula = "Q * (C + 100)",
                AllowedSewageFormula = "L * C / 2", DisallowedSewageFormula = "Q * (C + 100) / 2" },
            new() { Date1 = Split, Date2 = End, AllowedFormula = "L * C", DisallowedFormula = "Q * (C + 100)",
                AllowedSewageFormula = "L * C / 2", DisallowedSewageFormula = "Q * (C + 100) / 2" }
        ];
        public List<NerkhByConsumptionInputDto> RateRequests { get; } = [];
        public List<(string From, string To)> CoefficientRequests { get; } = [];
        public ZaribGetDto ZoneCoefficients { get; set; } = new() { Zb3 = 1 };
        public string? HistoricalRateFormula { get; set; }
        public int CustomerLookups { get; private set; }
        public int MeterLookups { get; private set; }
        public int LastBillLookups { get; private set; }
        public IOldTariffEngine Engine { get; }

        public Fixture()
        {
            Assembly assembly = typeof(IOldTariffEngine).Assembly;
            Type engineType = assembly.GetType(
                "Aban360.OldCalcPool.Application.Features.Processing.Handlers.Commands.Implementations.OldTariffEngine",
                throwOnError: true)!;
            ConstructorInfo constructor = Assert.Single(engineType.GetConstructors());
            Engine = (IOldTariffEngine)constructor.Invoke(constructor.GetParameters().Select(CreateDependency).ToArray());
        }

        public Task<AbBahaCalculationDetails> Calculate(CalculationInput input) => input switch
        {
            CalculationInput.StoredReadings => Engine.Handle(new MeterInfoInputDto { BillId = BillId }, CancellationToken.None),
            CalculationInput.SuppliedReadings => Engine.Handle(Reading(100, 130), CancellationToken.None),
            CalculationInput.ImaginarySubscriber => Engine.Handle(new MeterImaginaryInputDto
            {
                MeterPreviousData = Reading(100, 130),
                CustomerInfo = new CustomerDetailInfoInputDto
                {
                    ZoneId = ZoneId, Radif = CustomerNumber, UsageId = 1, BranchType = 1, DomesticUnit = 1,
                    SewageCalcState = 2, SewageInstallationDateJalali = "1400/01/01"
                }
            }, CancellationToken.None),
            CalculationInput.SuppliedMonthlyAverage => Engine.Handle(
                new MeterDateInfoWithMonthlyConsumptionOutputDto(BillId, Start, End, 30), CancellationToken.None),
            CalculationInput.LastBillMonthlyAverage => Engine.Handle(
                new MeterDateInfoByLastMonthlyConsumptionOutputDto(BillId, Start, End), CancellationToken.None),
            _ => throw new ArgumentOutOfRangeException(nameof(input))
        };

        private object CreateDependency(ParameterInfo parameter)
        {
            Type contract = parameter.ParameterType;
            if (!contract.IsPublic)
            {
                // The engine and the calculators are internal. Use their real implementations.
                string implementationName = contract.Namespace + "." + contract.Name[1..];
                return Activator.CreateInstance(contract.Assembly.GetType(implementationName, throwOnError: true)!,
                    nonPublic: true)!;
            }

            TariffEngineTests.QueryStub stub = (TariffEngineTests.QueryStub)DispatchProxy.Create(
                contract, typeof(TariffEngineTests.QueryStub));
            stub.Respond = Respond;
            return stub;
        }

        private object Respond(MethodInfo method, object?[] arguments)
        {
            if (method.ReturnType == typeof(Task<CustomerInfoOutputDto>) && method.Name == "GetInfo")
            {
                Assert.Equal(BillId, arguments[0]);
                CustomerLookups++;
                return Task.FromResult(Customer);
            }
            if (method.ReturnType == typeof(Task<MeterInfoOutputDto>) && method.Name == "GetInfo")
            {
                Assert.Equal(new CustomerInfoInputDto(ZoneId, CustomerNumber), Assert.Single(arguments));
                MeterLookups++;
                return Task.FromResult(new MeterInfoOutputDto(Start, End, 100, 130, null));
            }
            if (method.ReturnType == typeof(Task<BedBesConsumptionOutputDto>) && method.Name == "Get")
            {
                Assert.Equal(BillId, Assert.Single(arguments));
                LastBillLookups++;
                return Task.FromResult(new BedBesConsumptionOutputDto { ConsumptionAverage = 30 });
            }
            if (method.Name == "GetWithAggregatedNerkh")
            {
                RateRequests.Add(Assert.IsType<NerkhByConsumptionInputDto>(Assert.Single(arguments)));
                return Task.FromResult<(IEnumerable<NerkhGetDto>, IEnumerable<AbAzadFormulaDto>,
                    IEnumerable<ZaribGetDto>, int, IEnumerable<NerkhGetDto>)>((
                    Rates, Rates.Select(_ => new AbAzadFormulaDto { AllowedFormula = "L * C", DisallowedFormula = "Q * C" }),
                    Rates.Select(_ => ZoneCoefficients),
                    Rates.Length, Rates.Select(_ => new NerkhGetDto { Vaj = HistoricalRateFormula })));
            }
            if (method.Name == "GetZaribC")
            {
                string from = Assert.IsType<string>(arguments[0]);
                string to = Assert.IsType<string>(arguments[1]);
                CoefficientRequests.Add((from, to));
                return Task.FromResult(new ZaribCQueryDto { C = from == Split ? 300 : 100 });
            }
            if (method.Name == "GetByTown")
            {
                Assert.Equal(Customer.ZoneId, Assert.Single(arguments));
                return Task.FromResult(new Table1GetDto { olgo = 20 });
            }
            if (method.Name == "GetIdsByBillId")
            {
                Assert.Equal(BillId, Assert.Single(arguments));
                return Task.FromResult<IEnumerable<int>>([]);
            }
            throw new InvalidOperationException($"Unexpected query {method.DeclaringType?.Name}.{method.Name}");
        }
    }
}
