using System.Reflection;
using Aban360.CalculationPool.Application.Features.Sale.Handlers.Queries.Contracts;
using Aban360.CalculationPool.Application.Features.Sale.Handlers.Queries.Implementations;
using Aban360.CalculationPool.Application.Features.Sale.Validations;
using Aban360.CalculationPool.Domain.Features.Sale.Dto.Input;
using Aban360.CalculationPool.Domain.Features.Sale.Dto.Output;
using Aban360.CalculationPool.Persistence.Features.Sale.Queries.Contracts;
using Aban360.ClaimPool.Domain.Constants;
using Aban360.ClaimPool.Persistence.Features.Land.Queries.Contracts;
using Aban360.Common.BaseEntities;
using Aban360.Common.Exceptions;
using Aban360.OldCalcPool.Domain.Features.Rules.Dto.Queries;
using Aban360.OldCalcPool.Persistence.Features.Rules.Queries.Contracts;
using Aban360.ReportPool.GatewayAdhoc.Features.ConsumersInfo.Contracts;
using Xunit;

public sealed class AfterSaleCalculationReadabilityTests
{
    private static readonly short[] OrderedOfferingIds = [101, 201, 100, 200, 701, 702, 311, 312];

    [Fact]
    public async Task BeforeAfterSaleRulesPreserveAllThreeColumnsAndHeader()
    {
        // Fixed independent sale snapshots exercise the after-sale rules without database I/O.
        foreach (short? previousSiphon in new short?[] { null, 0, 100 })
        foreach (short? currentSiphon in new short?[] { null, 0, 100, 125 })
        foreach (bool waterDiameterChange in new[] { false, true })
        foreach (int currentUnits in new[] { 1, 2, 3 })
        foreach (bool removeBranch in new[] { false, true })
        foreach (SewageStateEnum sewageState in Enum.GetValues<SewageStateEnum>())
        foreach (bool? broker in new bool?[] { false, true, null })
        {
            List<int> services = [(int)CompanyServiceEnum.IsTaqirVahed, (int)CompanyServiceEnum.IsTaqirNam,
                (int)CompanyServiceEnum.QatVaslEnsheab, (int)CompanyServiceEnum.JabejaiiKontor, (int)CompanyServiceEnum.SifoonEzafe];
            if (waterDiameterChange) services.Add((int)CompanyServiceEnum.IsTaqirQotrEnsheab);
            if (previousSiphon is null && currentSiphon is not null) services.Add((int)CompanyServiceEnum.IsAfterSaleEnsheabFazelab);
            if (previousSiphon is not null && currentSiphon is not null && previousSiphon != currentSiphon) services.Add((int)CompanyServiceEnum.TaqirQotrSifoon);
            if (removeBranch) services.Add((int)CompanyServiceEnum.BarchidanEnsheab);

            AfterSaleInputDto input = Input(services);
            input.PreviousData.SiphonDiameterId = previousSiphon;
            input.CurrentData.SiphonDiameterId = currentSiphon;
            input.CurrentData.WaterDiameterId = waterDiameterChange ? (short)3 : (short)2;
            input.CurrentData.DomesticUnit = currentUnits;
            input.CurrentData.SewageDomesticUnit = currentUnits;
            input.CurrentData.HasWaterBroker = broker;
            Fixture fixture = new(sewageState, true);

            FlatReportOutput<SaleHeaderOutputDto, AfterSaleDataOutputDto> actual = await fixture.Handler.Handle(input, CancellationToken.None);
            Assert.Equal("پس از فروش", actual.Title);
            Assert.Equal(2, fixture.Sale.Inputs.Count);
            Assert.Equal(ToExpectedSaleInput(input.PreviousData, input), fixture.Sale.Inputs[0]);
            Assert.Equal(ToExpectedSaleInput(input.CurrentData, input), fixture.Sale.Inputs[1]);
            Assert.Equal(OrderedOfferingIds, fixture.OfferingIds);
            Assert.Equal(new[] { 301, 303, 308 }, fixture.Table3Ids);
            Assert.Equal(input.ZoneId, fixture.Table3Zone);
            Assert.Equal(input.CurrentData.UsageId, fixture.Table3Usage);
            Assert.Equal(currentSiphon > 0 ? 0 : 1, fixture.SewageLookups);
            Assert.Equal(broker.HasValue ? 0 : 1, fixture.BrokerLookups);
            Assert.Equal(currentSiphon > 0 ? new[] { "sale", "sale", "offerings", "table3" }.Concat(broker.HasValue ? Array.Empty<string>() : ["broker"]) :
                new[] { "sale", "sale", "offerings", "table3", "sewage" }.Concat(broker.HasValue ? Array.Empty<string>() : ["broker"]), fixture.Calls);

            AfterSaleDataOutputDto expected = Expected(input, sewageState);
            Assert.Equal(expected.PreviousValue.ToArray(), actual.ReportData.PreviousValue.ToArray());
            Assert.Equal(expected.CurrentValue.ToArray(), actual.ReportData.CurrentValue.ToArray());
            Assert.Equal(expected.DifferentValue.ToArray(), actual.ReportData.DifferentValue.ToArray());
            AssertHeader(expected.DifferentValue, actual.ReportHeader, broker ?? true);
        }
    }

    [Fact]
    public async Task RealSaleHandlerCalculatesBothSidesBeforeAfterSaleDifference()
    {
        AfterSaleInputDto input = Input([(int)CompanyServiceEnum.IsTaqirVahed]);
        input.PreviousData.SiphonDiameterId = 100;
        input.CurrentData.SiphonDiameterId = 100;
        ISaleGetHandler sale = SaleCalculationReadabilityTests.CreateHandler(SewageStateEnum.Must, true);
        Fixture fixture = new(SewageStateEnum.Must, true, sale);

        FlatReportOutput<SaleHeaderOutputDto, AfterSaleDataOutputDto> result = await fixture.Handler.Handle(input, CancellationToken.None);

        SaleDataOutputDto water = result.ReportData.DifferentValue.Single(item => item.Id == 101);
        SaleDataOutputDto sewage = result.ReportData.DifferentValue.Single(item => item.Id == 201);
        SaleDataOutputDto waterArticle11 = result.ReportData.DifferentValue.Single(item => item.Id == 311);
        SaleDataOutputDto sewageArticle11 = result.ReportData.DifferentValue.Single(item => item.Id == 312);
        Assert.Equal(100003L, water.Amount);
        Assert.Equal(-100003L, water.Discount);
        Assert.Equal(200006L, water.FinalAmount);
        Assert.Equal(0L, sewage.FinalAmount);
        Assert.Equal(2206L, waterArticle11.FinalAmount);
        Assert.Equal(0L, sewageArticle11.FinalAmount);
        Assert.Equal(202212L, result.ReportHeader.PayableAmount);
        Assert.Equal(0L, result.ReportHeader.BrokerAmount);
        Assert.Empty(fixture.Table3Ids);
    }

    [Theory]
    [InlineData("water")]
    [InlineData("sewage-new")]
    [InlineData("sewage-diameter")]
    [InlineData("usage")]
    [InlineData("capacity")]
    [InlineData("previous-discount")]
    [InlineData("current-discount")]
    public async Task ExistingServiceValidationRejectsBeforeCalculatingSale(string scenario)
    {
        AfterSaleInputDto input = Input([(int)CompanyServiceEnum.IsTaqirVahed]);
        switch (scenario)
        {
            case "water": input.CurrentData.WaterDiameterId = 3; break;
            case "sewage-new": input.CurrentData.SiphonDiameterId = 100; break;
            case "sewage-diameter": input.PreviousData.SiphonDiameterId = 100; input.CurrentData.SiphonDiameterId = 125; break;
            case "usage": input.CurrentData.UsageId = 2; break;
            case "capacity": input.PreviousData.UsageId = 3; input.CurrentData.UsageId = 3; input.CurrentData.ContractualCapacity++; break;
            case "previous-discount": input.PreviousData.DiscountCount = null; break;
            case "current-discount": input.CurrentData.DiscountCount = null; break;
        }
        Fixture fixture = new(SewageStateEnum.Must, false);
        AfterSaleException error = await Assert.ThrowsAsync<AfterSaleException>(() => fixture.Handler.Handle(input, CancellationToken.None));
        if (scenario == "water")
            Assert.Equal("قطر کنتور نسبت به اطلاعات قبلی تغییر کرده است. لطفاً خدمت تغییر قطر انشعاب آب را نیز انتخاب نمایید.", error.Message);
        if (scenario == "sewage-diameter")
            Assert.Equal("قطر سیفون نسبت به اطلاعات قبلی تغییر کرده است. لطفاً خدمت تغییر قطر فاضلاب را نیز انتخاب نمایید.", error.Message);
        Assert.Empty(fixture.Calls);
    }

    [Fact]
    public async Task MeterLevelChangeUsesFinancialItem304AndIncludesItsTax()
    {
        Fixture fixture = new(SewageStateEnum.Must, false);
        FlatReportOutput<SaleHeaderOutputDto, AfterSaleDataOutputDto> result = await fixture.Handler.Handle(
            Input([(int)CompanyServiceEnum.TaqirSathCounter, (int)CompanyServiceEnum.IsTaqirNam]), CancellationToken.None);
        Assert.Equal(new[] { 304, 301 }, fixture.Table3Ids);
        Assert.Equal(4000L, result.ReportData.DifferentValue.Single(item => item.Id == 304).FinalAmount);
        Assert.Equal(0L, result.ReportData.PreviousValue.Single(item => item.Id == 304).FinalAmount);
        Assert.Equal(0L, result.ReportData.CurrentValue.Single(item => item.Id == 304).FinalAmount);
        Assert.Equal(500L, result.ReportData.DifferentValue.Single(item => item.Id == 550).FinalAmount);
    }

    [Fact]
    public async Task MissingMeterLevelTariffReturnsMeaningfulErrorInsteadOfUndercharging()
    {
        Fixture fixture = new(SewageStateEnum.Must, false, missingMeterLevelTariff: true);
        AfterSaleException error = await Assert.ThrowsAsync<AfterSaleException>(() => fixture.Handler.Handle(
            Input([(int)CompanyServiceEnum.TaqirSathCounter]), CancellationToken.None));
        Assert.Equal(new[] { 304 }, fixture.Table3Ids);
        Assert.Contains("304", error.Message);
    }

    [Theory]
    [InlineData(false, -510)]
    [InlineData(true, -850)]
    public async Task RefundRulesMakeOriginalAmountMinusDiscountDifferentFromPayable(bool removeBranch, long payable)
    {
        List<int> services = [(int)CompanyServiceEnum.IsTaqirVahed, (int)CompanyServiceEnum.SifoonEzafe];
        if (removeBranch) services.Add((int)CompanyServiceEnum.BarchidanEnsheab);
        AfterSaleInputDto input = Input(services);
        input.HasWaterArticle11 = false;
        input.HasSewageArticle11 = false;
        input.PreviousData.SiphonDiameterId = 100;
        input.CurrentData.SiphonDiameterId = 100;
        input.PreviousData.IsWaterDiscount = false;
        input.CurrentData.IsWaterDiscount = false;
        input.PreviousData.IsSewageDiscount = false;
        input.CurrentData.IsSewageDiscount = false;
        input.CurrentData.DomesticUnit = 1;
        input.CurrentData.SewageDomesticUnit = 1;
        Fixture fixture = new(SewageStateEnum.Must, false);

        FlatReportOutput<SaleHeaderOutputDto, AfterSaleDataOutputDto> result = await fixture.Handler.Handle(input, CancellationToken.None);
        Assert.Equal(-1700L, result.ReportData.DifferentValue.Sum(item => item.Amount - (item.Discount ?? 0)));
        Assert.Equal(payable, result.ReportData.DifferentValue.Sum(item => item.FinalAmount));
        Assert.Equal(payable, result.ReportHeader.PayableAmount);
        await CalculationRequestPricingReadabilityTests.AssertAfterSalePersistenceAmounts(result.ReportData.DifferentValue, payable);
    }

    [Fact]
    public async Task NameChangeChargesOnlyNameAndItsTaxWithoutCallingSale()
    {
        AfterSaleInputDto input = Input([(int)CompanyServiceEnum.IsTaqirNam]);
        input.PreviousData.SiphonDiameterId = input.CurrentData.SiphonDiameterId = 100;
        input.PreviousData.SewageDomesticUnit = input.CurrentData.SewageDomesticUnit = 0;
        Fixture fixture = new(SewageStateEnum.Must, false);
        FlatReportOutput<SaleHeaderOutputDto, AfterSaleDataOutputDto> result = await fixture.Handler.Handle(input, CancellationToken.None);
        Assert.Empty(fixture.Sale.Inputs);
        Assert.Equal(new short[] { 301, 550 }, result.ReportData.DifferentValue.Where(item => item.FinalAmount != 0).Select(item => item.Id));
        Assert.Equal(1100L, result.ReportHeader.PayableAmount);
    }

    [Theory]
    [InlineData(CompanyServiceEnum.IsTaqirVahed)]
    [InlineData(CompanyServiceEnum.IsTaqirKarbari)]
    [InlineData(CompanyServiceEnum.IsZarfiatQarardadi)]
    [InlineData(CompanyServiceEnum.TajmiEdqam)]
    [InlineData(CompanyServiceEnum.BarchidanEnsheab)]
    public async Task SharedServiceAloneNeverChargesSewage(CompanyServiceEnum service)
    {
        AfterSaleInputDto input = Input([(int)service]);
        input.PreviousData.SiphonDiameterId = input.CurrentData.SiphonDiameterId = 100;
        Fixture fixture = new(SewageStateEnum.Must, false);
        FlatReportOutput<SaleHeaderOutputDto, AfterSaleDataOutputDto> result = await fixture.Handler.Handle(input, CancellationToken.None);
        Assert.True(result.ReportData.DifferentValue.Single(item => item.Id == 101).FinalAmount > 0);
        Assert.All(result.ReportData.DifferentValue.Where(item => item.Id is 201 or 200 or 702 or 312), item => Assert.Equal(0L, item.FinalAmount));
        Assert.All(result.ReportData.PreviousValue.Where(item => item.Id is 201 or 200 or 702 or 312), item => Assert.Equal(0L, item.Amount));
        Assert.All(result.ReportData.CurrentValue.Where(item => item.Id is 201 or 200 or 702 or 312), item => Assert.Equal(0L, item.Amount));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task DedicatedSewageServicePricesSewageAndOnlySelectedWater(bool withWaterService)
    {
        List<int> services = [(int)CompanyServiceEnum.TaqirQotrSifoon];
        if (withWaterService) services.Add((int)CompanyServiceEnum.IsTaqirVahed);
        AfterSaleInputDto input = Input(services);
        input.PreviousData.SiphonDiameterId = 100;
        input.CurrentData.SiphonDiameterId = 125;
        Fixture fixture = new(SewageStateEnum.Must, false);
        FlatReportOutput<SaleHeaderOutputDto, AfterSaleDataOutputDto> result = await fixture.Handler.Handle(input, CancellationToken.None);
        Assert.Equal(620L, result.ReportData.DifferentValue.Single(item => item.Id == 201).FinalAmount);
        Assert.Equal(375L, result.ReportData.DifferentValue.Single(item => item.Id == 200).FinalAmount);
        Assert.Equal(withWaterService ? 1100L : 0L, result.ReportData.DifferentValue.Single(item => item.Id == 101).FinalAmount);
    }

    [Fact]
    public async Task SharedWaterServiceWithoutSiphonDoesNotChargeArticle2()
    {
        Fixture fixture = new(SewageStateEnum.Must, false);
        FlatReportOutput<SaleHeaderOutputDto, AfterSaleDataOutputDto> result = await fixture.Handler.Handle(Input([(int)CompanyServiceEnum.IsTaqirVahed]), CancellationToken.None);
        Assert.Equal(0L, result.ReportData.DifferentValue.Single(item => item.Id == 79).FinalAmount);
        Assert.Equal(0, fixture.SewageLookups);
    }

    [Fact]
    public async Task NewSewageConnectionSkipsPreviousSaleAndDoesNotChargeWater()
    {
        AfterSaleInputDto input = Input([(int)CompanyServiceEnum.IsAfterSaleEnsheabFazelab]);
        input.CurrentData.SiphonDiameterId = 100;
        Fixture fixture = new(SewageStateEnum.Must, false);
        FlatReportOutput<SaleHeaderOutputDto, AfterSaleDataOutputDto> result = await fixture.Handler.Handle(input, CancellationToken.None);
        Assert.Single(fixture.Sale.Inputs);
        Assert.Equal(2020L, result.ReportData.DifferentValue.Single(item => item.Id == 201).FinalAmount);
        Assert.Equal(300L, result.ReportData.DifferentValue.Single(item => item.Id == 200).FinalAmount);
        Assert.Equal(0L, result.ReportData.DifferentValue.Single(item => item.Id == 101).FinalAmount);
        Assert.Equal(0L, result.ReportData.PreviousValue.Single(item => item.Id == 201).FinalAmount);
    }

    [Fact]
    public async Task RealSaleHandlerPricesOnlySewageForDedicatedService()
    {
        AfterSaleInputDto input = Input([(int)CompanyServiceEnum.SifoonEzafe]);
        input.PreviousData.SiphonDiameterId = input.CurrentData.SiphonDiameterId = 100;
        input.PreviousData.IsSewageDiscount = input.CurrentData.IsSewageDiscount = false;
        input.CurrentData.SewageDomesticUnit = 5;
        ISaleGetHandler sale = SaleCalculationReadabilityTests.CreateHandler(SewageStateEnum.Must, false);
        Fixture fixture = new(SewageStateEnum.Must, false, sale);
        FlatReportOutput<SaleHeaderOutputDto, AfterSaleDataOutputDto> result = await fixture.Handler.Handle(input, CancellationToken.None);
        Assert.True(result.ReportData.DifferentValue.Single(item => item.Id == 201).FinalAmount > 0);
        Assert.All(result.ReportData.DifferentValue.Where(item => item.Id is 101 or 100 or 701 or 311), item => Assert.Equal(0L, item.FinalAmount));
        Assert.All(result.ReportData.PreviousValue.Where(item => item.Id is 101 or 100 or 701 or 311), item => Assert.Equal(0L, item.Amount));
        Assert.All(result.ReportData.CurrentValue.Where(item => item.Id is 101 or 100 or 701 or 311), item => Assert.Equal(0L, item.Amount));
    }

    private static AfterSaleInputDto Input(ICollection<int> services) => new()
    {
        ZoneId = 131420, Block = "test", HasWaterArticle11 = true, HasSewageArticle11 = true,
        CompanyServiceIds = services,
        PreviousData = new() { WaterDiameterId = 2, UsageId = 1, DomesticUnit = 2, SewageDomesticUnit = 2, ContractualCapacity = 5,
            CommertialUnit = 4, OtherUnit = 7, SewageContractualCapacity = 8, SewageCommertialUnit = 9, SewageOtherUnit = 3,
            DiscountTypeId = 1, DiscountCount = 1, IsWaterDiscount = true, IsSewageDiscount = false, HasWaterBroker = false },
        CurrentData = new() { WaterDiameterId = 2, UsageId = 1, DomesticUnit = 3, SewageDomesticUnit = 3, ContractualCapacity = 6,
            CommertialUnit = 5, OtherUnit = 8, SewageContractualCapacity = 9, SewageCommertialUnit = 10, SewageOtherUnit = 4,
            DiscountTypeId = 10, DiscountCount = 2, IsWaterDiscount = false, IsSewageDiscount = true, HasWaterBroker = true }
    };

    private static SaleInputDto ToExpectedSaleInput(AfterSaleItemsInputDto side, AfterSaleInputDto input) => new()
    {
        ZoneId = input.ZoneId, Block = input.Block, HasWaterArticle11 = input.HasWaterArticle11, HasSewageArticle11 = input.HasSewageArticle11,
        UsageId = side.UsageId, WaterDiameterId = side.WaterDiameterId, SiphonDiameterId = side.SiphonDiameterId, HasWaterBroker = side.HasWaterBroker,
        ContractualCapacity = side.ContractualCapacity, DomesticUnit = side.DomesticUnit, CommertialUnit = side.CommertialUnit, OtherUnit = side.OtherUnit,
        SewageContractualCapacity = side.SewageContractualCapacity, SewageDomesticUnit = side.SewageDomesticUnit, SewageCommertialUnit = side.SewageCommertialUnit,
        SewageOtherUnit = side.SewageOtherUnit, DiscountTypeId = side.DiscountTypeId, DiscountCount = side.DiscountCount,
        IsWaterDiscount = side.IsWaterDiscount, IsSewageDiscount = side.IsSewageDiscount
    };

    private static List<SaleDataOutputDto> SaleSnapshot(SaleInputDto input)
    {
        List<SaleDataOutputDto> rows = new();
        Add(100, input.WaterDiameterId * 100, null);
        Add(701, input.WaterDiameterId * 200, null);
        if (input.HasWaterArticle11) Add(311, input.DomesticUnit * 100, input.IsWaterDiscount ? 20 : null);
        Add(101, input.DomesticUnit * 1000, input.IsWaterDiscount ? 100 : null);
        if (input.SiphonDiameterId > 0)
        {
            Add(200, input.SiphonDiameterId.Value * 3, null);
            Add(702, input.SiphonDiameterId.Value * 4, null);
            if (input.HasSewageArticle11) Add(312, input.SewageDomesticUnit * 150, input.IsSewageDiscount ? 30 : null);
            Add(201, input.SewageDomesticUnit * 700, input.IsSewageDiscount ? 80 : null);
        }
        else Add(79, 987654, 0); // Sale's Article 2 must be discarded and calculated again on the difference.
        return rows;
        void Add(short id, long amount, long? discount) => rows.Add(new(id, "Sale title", amount, discount, amount - (discount ?? 0), input.DiscountTypeId ?? 0));
    }

    private static AfterSaleDataOutputDto Expected(AfterSaleInputDto input, SewageStateEnum state)
    {
        List<SaleDataOutputDto> prior = SaleSnapshot(ToExpectedSaleInput(input.PreviousData, input));
        List<SaleDataOutputDto> next = SaleSnapshot(ToExpectedSaleInput(input.CurrentData, input));
        List<SaleDataOutputDto> previous = new();
        List<SaleDataOutputDto> current = new();
        List<SaleDataOutputDto> difference = new();
        foreach (short id in OrderedOfferingIds)
        {
            SaleDataOutputDto a = Normalize(prior, id);
            SaleDataOutputDto b = Normalize(next, id);
            previous.Add(a); current.Add(b);
            bool useNew = id switch
            {
                100 or 701 => input.PreviousData.WaterDiameterId != input.CurrentData.WaterDiameterId,
                200 or 702 => input.PreviousData.SiphonDiameterId == null || input.CurrentData.SiphonDiameterId == null || input.PreviousData.SiphonDiameterId != input.CurrentData.SiphonDiameterId,
                _ => false
            };
            difference.Add(useNew ? b with { } : new(id, b.Title, b.Amount - a.Amount, (b.Discount ?? 0) - (a.Discount ?? 0), b.FinalAmount - a.FinalAmount));
        }
        AddCharge(301, "Table 301", 1000);
        AddCharge(303, "Table 303", 2000);
        AddCharge(308, "Table 308", 3000);
        long taxBase = 1000;
        if (input.CompanyServiceIds.Contains((int)CompanyServiceEnum.IsTaqirQotrEnsheab)) taxBase += difference.Single(i => i.Id == 100).FinalAmount;
        if (input.CompanyServiceIds.Contains((int)CompanyServiceEnum.TaqirQotrSifoon) && input.PreviousData.SiphonDiameterId.HasValue) taxBase += difference.Single(i => i.Id == 200).FinalAmount;
        AddCharge(550, "مالیات بر ارزش افزوده", (long)(taxBase * 0.1f));
        if (!(input.CurrentData.SiphonDiameterId > 0))
            AddCharge(79, "تبصره 2", state == SewageStateEnum.None ? 0 : (long)(difference.Single(i => i.Id == 101).FinalAmount * 0.1f));
        foreach (SaleDataOutputDto row in difference.Where(i => i.FinalAmount < 0))
            row.FinalAmount = row.Id is 101 or 201 ? (long)(row.FinalAmount * (input.CompanyServiceIds.Contains((int)CompanyServiceEnum.BarchidanEnsheab) ? 0.5f : 0.3f)) : 0;
        return new(previous, current, difference);

        void AddCharge(short id, string title, long value)
        {
            previous.Add(new(id, title, 0, 0, 0)); current.Add(new(id, title, 0, 0, 0)); difference.Add(new(id, title, value, 0, value));
        }
        static SaleDataOutputDto Normalize(IEnumerable<SaleDataOutputDto> rows, short id)
        {
            SaleDataOutputDto? item = rows.SingleOrDefault(i => i.Id == id);
            return new(id, $"Offering {id}", item?.Amount ?? 0, item == null ? 0 : item.Discount, item?.FinalAmount ?? 0);
        }
    }

    private static void AssertHeader(IEnumerable<SaleDataOutputDto> rows, SaleHeaderOutputDto header, bool broker)
    {
        SaleDataOutputDto[] items = rows.ToArray();
        SaleDataOutputDto[] company = items.Where(i => !broker || i.Id != 701).ToArray();
        Assert.Equal(broker, header.HasBroker);
        Assert.Equal(broker ? items.Single(i => i.Id == 701).Amount : 0, header.BrokerAmount);
        Assert.Equal(broker ? 1 : 0, header.BrokerItemCount);
        Assert.Equal(company.Sum(i => i.Amount), header.CompanyAmount);
        Assert.Equal(company.Sum(i => i.Discount), header.CompanyDiscountAmount);
        Assert.Equal(company.Sum(i => i.FinalAmount), header.CompanyFinalAmount);
        Assert.Equal(company.Length, header.CompanyItemCount);
        Assert.Equal(items.Sum(i => i.Amount), header.SumAmount);
        Assert.Equal(items.Sum(i => i.FinalAmount), header.PayableAmount);
        Assert.Equal(items.Length, header.ItemCount);
    }

    private sealed class Fixture
    {
        public List<string> Calls { get; } = new();
        public short[] OfferingIds { get; private set; } = [];
        public int[] Table3Ids { get; private set; } = [];
        public int Table3Zone { get; private set; }
        public int Table3Usage { get; private set; }
        public int SewageLookups { get; private set; }
        public int BrokerLookups { get; private set; }
        public SnapshotSale Sale { get; }
        public AfterSaleGetHandler Handler { get; }
        public Fixture(SewageStateEnum state, bool broker, ISaleGetHandler? sale = null, bool missingMeterLevelTariff = false)
        {
            Sale = new(Calls);
            Handler = new(sale ?? Sale, Proxy<IEquipmentBrokerAndZoneQueryService>(Broker), Proxy<IOfferingQueryService>(Offerings),
                Proxy<ITable3QueryService>(Table3), Proxy<IZoneAddHoc>((_, _) => throw new InvalidOperationException("Unexpected zone call")),
                Proxy<IT51QueryService>(Sewage), new AfterSaleValidator());
            object Broker(MethodInfo method, object?[] args) { BrokerLookups++; Calls.Add("broker"); return Task.FromResult(new EquipmentBrokerOutputDto { Id = broker ? 1 : 0 }); }
            object Offerings(MethodInfo method, object?[] args)
            {
                Calls.Add("offerings"); OfferingIds = ((IEnumerable<short>)args[0]!).ToArray();
                return Task.FromResult<IEnumerable<NumericDictionary>>(OfferingIds.Select(i => new NumericDictionary(i, $"Offering {i}")).ToArray());
            }
            object Table3(MethodInfo method, object?[] args)
            {
                Calls.Add("table3"); Table3InputDto input = (Table3InputDto)args[0]!; Table3Ids = input.CompanyServiceIds.ToArray(); Table3Zone = input.ZoneId; Table3Usage = input.UsageId;
                return Task.FromResult<IEnumerable<Table3GetDto>>(Table3Ids.Where(i => !missingMeterLevelTariff || i != 304).Select(i => new Table3GetDto { CompanyServiceId = i, CompanyServiceTitle = $"Table {i}", Price = i == 301 ? 1000 : i == 303 ? 2000 : i == 304 ? 4000 : 3000 }).ToArray());
            }
            object Sewage(MethodInfo method, object?[] args) { if (method.Name != "GetSewageState") throw new InvalidOperationException(method.Name); Calls.Add("sewage"); SewageLookups++; return Task.FromResult(state); }
        }
    }
    private static T Proxy<T>(Func<MethodInfo, object?[], object> call) where T : class
    {
        T instance = DispatchProxy.Create<T, AfterSaleQueryProxy>();
        ((AfterSaleQueryProxy)(object)instance).Call = call;
        return instance;
    }
    private sealed class SnapshotSale(List<string> calls) : ISaleGetHandler
    {
        public List<SaleInputDto> Inputs { get; } = new();
        public Task<ReportOutput<SaleHeaderOutputDto, SaleDataOutputDto>> Handle(SaleInputDto inputDto, CancellationToken cancellationToken)
        {
            calls.Add("sale"); Inputs.Add(inputDto with { });
            return Task.FromResult(new ReportOutput<SaleHeaderOutputDto, SaleDataOutputDto>("Sale", new(), SaleSnapshot(inputDto)));
        }
        public Task<ReportOutput<SaleHeaderReportOutputDto, SaleDataOutputDto>> ReportHandle(SaleInputDto inputDto, CancellationToken cancellationToken) => throw new NotSupportedException();
    }
}

public class AfterSaleQueryProxy : DispatchProxy
{
    public Func<MethodInfo, object?[], object> Call { get; set; } = null!;
    protected override object Invoke(MethodInfo? method, object?[]? args) => Call(method!, args ?? []);
}
