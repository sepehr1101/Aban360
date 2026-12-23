using System.Reflection;
using Aban360.CalculationPool.Application.Features.Sale.Handlers.Queries.Contracts;
using Aban360.CalculationPool.Application.Features.Sale.Services;
using Aban360.CalculationPool.Domain.Features.Sale.Dto.Input;
using Aban360.CalculationPool.Domain.Features.Sale.Dto.Output;
using Aban360.ClaimPool.Application.Features.Request.Handler.Commands.Create.Implementations;
using Aban360.ClaimPool.Domain.Constants;
using Aban360.ClaimPool.Domain.Features.Request.Dto.Commands;
using Aban360.ClaimPool.Domain.Features.Request.Dto.Queries;
using Aban360.ClaimPool.Persistence.Features.Land.Queries.Contracts;
using Aban360.ClaimPool.Persistence.Features.Request.Queries.Contracts;
using Aban360.Common.BaseEntities;
using Aban360.Common.Db.Services;
using Aban360.Common.Exceptions;
using Aban360.Common.Extensions;
using Aban360.Common.Literals;
using Aban360.ReportPool.Domain.Base;
using Microsoft.Extensions.Configuration;
using Xunit;

public sealed class CalculationRequestPricingReadabilityTests
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task CalculationPreservesInputsAndReportTotals(bool afterSale)
    {
        Fixture fixture = new();
        string method = afterSale ? "CalculateAfterSaleAsync" : "CalculateSaleAsync";
        ReportOutput<SaleAndAfterSaleHeaderOutputDto, SaleAndAfterSaleDataOutputDto> report = await fixture.Invoke<Task<ReportOutput<SaleAndAfterSaleHeaderOutputDto, SaleAndAfterSaleDataOutputDto>>>(method, fixture.Current, CancellationToken.None);
        Assert.Equal(afterSale ? "after" : "sale", report.Title);
        // The original amount and discount totals remain independent of adjusted payable amounts.
        Assert.Equal(afterSale ? 800L : 1500L, report.ReportHeader.Amount);
        Assert.Equal(afterSale ? 30L : 100L, report.ReportHeader.Discount);
        Assert.Equal(afterSale ? 950L : 1400L, report.ReportHeader.FinalAmount);
        Assert.Equal(3, report.ReportHeader.ItemCount);
        Assert.Equal(afterSale ? new[] { new SaleAndAfterSaleDataOutputDto(101, "subscription", 1000, 100, 900, 2, "discount", false),
            new SaleAndAfterSaleDataOutputDto(701, "equipment", -200, -20, 0, 9, "", false),
            new SaleAndAfterSaleDataOutputDto(201, "discount change", 0, -50, 50, 2, "discount", false) } :
            new[] { new SaleAndAfterSaleDataOutputDto(101, "subscription", 1000, 100, 900, 2, "discount", false),
            new SaleAndAfterSaleDataOutputDto(701, "equipment", 500, 0, 500, 0, "", false) }, report.ReportData);
        if (afterSale)
        {
            AfterSaleInputDto input = Assert.IsType<AfterSaleInputDto>(fixture.CalculationInput);
            Assert.Equal(new[] { 77 }, input.CompanyServiceIds);
            Assert.Equal(fixture.Current.ZoneId, input.ZoneId);
            Assert.Equal(fixture.Current.BlockId, input.Block);
            Assert.False(input.HasWaterArticle11);
            Assert.False(input.HasSewageArticle11);
            Assert.Equal(2, input.PreviousData.WaterDiameterId);
            Assert.Equal<short?>(100, input.PreviousData.SiphonDiameterId);
            Assert.Equal(4, input.PreviousData.DomesticUnit);
            Assert.Equal(3, input.PreviousData.SewageDomesticUnit);
            Assert.Equal(2, input.PreviousData.DiscountCount);
            Assert.Equal(10, input.PreviousData.DiscountTypeId);
            Assert.Equal(3, input.CurrentData.WaterDiameterId);
            Assert.Equal<short?>(125, input.CurrentData.SiphonDiameterId);
            Assert.Equal(11, input.CurrentData.SewageDomesticUnit);
            Assert.Equal(2, input.CurrentData.DiscountTypeId);
            Assert.Equal(1, input.CurrentData.DiscountCount);
            Assert.Equal(new[] { "member", "previous", "services", "after", "discount" }, fixture.Calls);
        }
        else
        {
            SaleInputDto input = Assert.IsType<SaleInputDto>(fixture.CalculationInput);
            Assert.Equal(3, input.WaterDiameterId);
            Assert.Equal<short?>(125, input.SiphonDiameterId);
            Assert.Equal(11, input.SewageDomesticUnit);
            Assert.Equal(2, input.DiscountTypeId);
            Assert.Equal(1, input.DiscountCount);
            Assert.True(input.HasWaterArticle11);
            Assert.True(input.HasSewageArticle11);
            Assert.Equal(new[] { "mother", "sale", "discount" }, fixture.Calls);
        }
    }

    [Theory]
    [InlineData(1, 0, 5, 0, 131420)] // Domestic: Article 11 and subscription need domestic units.
    [InlineData(2, 0, 0, 3, 131420)] // Commercial: Article 11 needs contractual capacity.
    [InlineData(3, 2, 0, 3, 131420)] // Mixed: both Article 11 bases are needed.
    [InlineData(34, 2, 0, 0, 131420)] // Residence: subscription needs a non-domestic base.
    [InlineData(2, 0, 0, 0, 140001)] // Village: subscription still needs a base.
    [InlineData(1, -1, 5, 2, 131420)]
    public async Task NewSaleRejectsMissingSewageValuesBeforePricingOrPersistence(int usage, int units, int capacity, int commercial, int zone)
    {
        Fixture fixture = new();
        fixture.Current.UsageId = usage;
        fixture.Current.ZoneId = zone;
        fixture.Current.SewageDomesticUnit = units;
        fixture.Current.SewageContractualCapacity = capacity;
        fixture.Current.SewageCommercialUnit = commercial;
        await Assert.ThrowsAsync<SaleException>(() => fixture.Service.CalculationRequestAsync(fixture.Current.TrackNumber, 666, CancellationToken.None));
        Assert.Equal(new[] { "tracking", "moshtrak", "sewage" }, fixture.Calls);
    }

    [Fact]
    public async Task NewSaleCalculatesBothSewageItemsFromIndependentValues()
    {
        Fixture fixture = new(realSale: true);
        fixture.Current.DiscountTypeId = 0;
        fixture.Current.DiscountCount = 0;
        fixture.Current.DomesticUnit = 5;
        fixture.Current.SewageDomesticUnit = 2;
        ReportOutput<SaleAndAfterSaleHeaderOutputDto, SaleAndAfterSaleDataOutputDto> report = await fixture.Invoke<Task<ReportOutput<SaleAndAfterSaleHeaderOutputDto, SaleAndAfterSaleDataOutputDto>>>("CalculateSaleAsync", fixture.Current, CancellationToken.None);
        Assert.Equal(6602L, report.ReportData.Single(row => row.Id == 312).Amount);
        Assert.Equal((long)(100003L * 2 * 0.7f), report.ReportData.Single(row => row.Id == 201).Amount);
        Assert.Equal(5515L, report.ReportData.Single(row => row.Id == 311).Amount);
        Assert.Equal(500015L, report.ReportData.Single(row => row.Id == 101).Amount);
    }

    [Theory]
    [InlineData(0, 2)]
    [InlineData(1, 1)]
    [InlineData(2, 0)]
    public async Task NewSaleSubtractsInheritedDomesticUnitsWithoutChangingTheRequestOrSewage(int inheritedUnits, int chargeableUnits)
    {
        Fixture fixture = new(realSale: true, motherShare: new() { DomesticUnit = inheritedUnits });
        fixture.Current.DomesticUnit = 2;
        fixture.Current.SewageDomesticUnit = 3;
        fixture.Current.DiscountTypeId = 0;
        ReportOutput<SaleAndAfterSaleHeaderOutputDto, SaleAndAfterSaleDataOutputDto> report =
            await fixture.Invoke<Task<ReportOutput<SaleAndAfterSaleHeaderOutputDto, SaleAndAfterSaleDataOutputDto>>>("CalculateSaleAsync", fixture.Current, CancellationToken.None);
        Assert.Equal(100003L * chargeableUnits, report.ReportData.Where(row => row.Id == 101).Sum(row => row.Amount));
        Assert.Equal(1103L * chargeableUnits, report.ReportData.Where(row => row.Id == 311).Sum(row => row.Amount));
        Assert.Equal((long)(100003L * 3 * 0.7f), report.ReportData.Single(row => row.Id == 201).Amount);
        Assert.Equal(3301L * 3, report.ReportData.Single(row => row.Id == 312).Amount);
        Assert.Equal(2, fixture.Current.DomesticUnit);
        Assert.Equal(3, fixture.Current.SewageDomesticUnit);
        Assert.Contains(report.ReportData, row => row.Id == 100 && row.Amount > 0);
    }

    [Fact]
    public async Task NewSaleSubtractsInheritedNonDomesticCapacityAndCommercialUnits()
    {
        Fixture fixture = new(realSale: true, motherShare: new() { ContractualCapacity = 20, CommercialUnit = 2, OtherUnit = 3 });
        fixture.Current.UsageId = 2;
        fixture.Current.DomesticUnit = 0;
        fixture.Current.ContractualCapacity = 100;
        fixture.Current.CommercialUnit = 6;
        fixture.Current.DiscountTypeId = 0;
        ReportOutput<SaleAndAfterSaleHeaderOutputDto, SaleAndAfterSaleDataOutputDto> report =
            await fixture.Invoke<Task<ReportOutput<SaleAndAfterSaleHeaderOutputDto, SaleAndAfterSaleDataOutputDto>>>("CalculateSaleAsync", fixture.Current, CancellationToken.None);
        Assert.Equal((long)(1.2345f * 285000 * 80) + 1140000L * 4, report.ReportData.Single(row => row.Id == 101).Amount);
        Assert.Equal(2207L * 80, report.ReportData.Single(row => row.Id == 311).Amount);
        Assert.Equal(100, fixture.Current.ContractualCapacity);
        Assert.Equal(6, fixture.Current.CommercialUnit);
        Assert.Equal(7, fixture.Current.OtherUnit);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    public async Task InheritedUnitsLimitWaterDiscountAndPermitZeroChargeableUnits(int inheritedUnits)
    {
        Fixture fixture = new(realSale: true, motherShare: new() { DomesticUnit = inheritedUnits });
        fixture.Current.s34 = 0;
        fixture.Current.DomesticUnit = 2;
        fixture.Current.DiscountTypeId = 1;
        fixture.Current.DiscountCount = 2;
        ReportOutput<SaleAndAfterSaleHeaderOutputDto, SaleAndAfterSaleDataOutputDto> report =
            await fixture.Invoke<Task<ReportOutput<SaleAndAfterSaleHeaderOutputDto, SaleAndAfterSaleDataOutputDto>>>("CalculateSaleAsync", fixture.Current, CancellationToken.None);
        Assert.Equal(100003L * (2 - inheritedUnits), report.ReportData.Where(row => row.Id == 101).Sum(row => row.Discount) ?? 0);
        Assert.Equal(0L, report.ReportData.Where(row => row.Id == 101).Sum(row => row.FinalAmount));
        Assert.Equal(2, fixture.Current.DiscountCount);
        SaleInputDto originalInput = Assert.IsType<SaleInputDto>(fixture.CalculationInput);
        ReportOutput<SaleHeaderOutputDto, SaleDataOutputDto> raw = await SaleCalculationReadabilityTests.CreateHandler(SewageStateEnum.Must, false)
            .Handle(originalInput, CancellationToken.None);
        Assert.Equal(100003L * (2 - inheritedUnits), raw.ReportData.Single(row => row.Id == 101).Discount);
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(3)]
    public async Task InvalidInheritedShareIsRejectedBeforePersistence(int inheritedUnits)
    {
        Fixture fixture = new(realSale: true, motherShare: new() { DomesticUnit = inheritedUnits });
        fixture.Current.DomesticUnit = 2;
        await Assert.ThrowsAsync<SaleException>(() =>
            fixture.Service.CalculationRequestAsync(fixture.Current.TrackNumber, 666, CancellationToken.None));
    }

    [Fact]
    public async Task AfterSaleNeverReadsOrSubtractsMotherShare()
    {
        Fixture fixture = new(group: 2, motherShare: new() { DomesticUnit = 4, ContractualCapacity = 7 });
        await fixture.Invoke<Task<ReportOutput<SaleAndAfterSaleHeaderOutputDto, SaleAndAfterSaleDataOutputDto>>>("CalculateAfterSaleAsync", fixture.Current, CancellationToken.None);
        Assert.DoesNotContain("mother", fixture.Calls);
        AfterSaleInputDto input = Assert.IsType<AfterSaleInputDto>(fixture.CalculationInput);
        Assert.Equal(5, input.CurrentData.DomesticUnit);
        Assert.Equal(8, input.CurrentData.ContractualCapacity);
    }

    [Theory]
    [InlineData(1, 0, 0, 0, 0, 131420)] // Water-only sale remains unchanged.
    [InlineData(2, 125, 0, 0, 2, 131420)] // After-sale validates subscription, not Article 11.
    [InlineData(1, 125, 0, 0, 2, 140001)] // Village commercial units suffice for subscription.
    public async Task NewSewageValidationDoesNotAffectOtherCases(int group, int siphon, int units, int capacity, int commercial, int zone)
    {
        Fixture fixture = new(group, SewageStateEnum.Cannot);
        fixture.Current.MainSiphon = siphon;
        fixture.Current.ZoneId = zone;
        fixture.Current.UsageId = 2;
        fixture.Current.SewageDomesticUnit = units;
        fixture.Current.SewageContractualCapacity = capacity;
        fixture.Current.SewageCommercialUnit = commercial;
        // Fixture has no bill ID; reaching persistence means pricing validation passed.
        await Assert.ThrowsAsync<InvalidBillIdException>(() => fixture.Service.CalculationRequestAsync(fixture.Current.TrackNumber, 666, CancellationToken.None));
        Assert.Contains(group == 1 ? "sale" : "after", fixture.Calls);
    }

    [Fact]
    public async Task AfterSaleRejectsMissingCurrentSewageBasisBeforeCalculatingRefund()
    {
        Fixture fixture = new(group: 2, serviceIds: [3]);
        fixture.Current.SewageDomesticUnit = 0;
        fixture.Current.SewageCommercialUnit = 0;
        fixture.Current.SewageOtherUnit = 0;
        fixture.Current.SewageContractualCapacity = 0;
        await Assert.ThrowsAsync<SaleException>(() => fixture.Service.CalculationRequestAsync(fixture.Current.TrackNumber, 666, CancellationToken.None));
        Assert.DoesNotContain("after", fixture.Calls);
    }

    [Theory]
    [InlineData(0, -300)]
    [InlineData(300, 0)]
    [InlineData(800, 500)]
    public async Task AdjustedAfterSaleTotalFlowsIntoKartAndGhest(long newCharge, long expectedPayable)
    {
        SaleDataOutputDto[] items = [new(101, "refund", -1000, 0, -300), new(701, "no equipment refund", -400, 0, 0),
            new(301, "new charge", newCharge, 0, newCharge)];
        await AssertAfterSalePersistenceAmounts(items, expectedPayable);
    }

    [Fact]
    public async Task DiscountOnlyChangeIsIncludedEvenWhenOriginalAmountIsZero()
    {
        SaleDataOutputDto[] items = [new(101, "discount change", 0, -200, 200), new(201, "no change", 0, 0, 0)];
        await AssertAfterSalePersistenceAmounts(items, 200);
    }

    internal static async Task AssertAfterSalePersistenceAmounts(IEnumerable<SaleDataOutputDto> items, long expectedPayable)
    {
        Fixture fixture = new(afterSaleItems: items.ToArray());
        ReportOutput<SaleAndAfterSaleHeaderOutputDto, SaleAndAfterSaleDataOutputDto> report = await fixture.Invoke<Task<ReportOutput<SaleAndAfterSaleHeaderOutputDto, SaleAndAfterSaleDataOutputDto>>>("CalculateAfterSaleAsync", fixture.Current, CancellationToken.None);
        Assert.Equal(expectedPayable, report.ReportHeader.FinalAmount);
        Assert.Equal(expectedPayable, report.ReportData.Sum(row => row.FinalAmount));
        Assert.Equal(items.Sum(row => row.Amount), report.ReportHeader.Amount);
        Assert.Equal(items.Sum(row => row.Discount) ?? 0, report.ReportHeader.Discount);

        ICollection<KartInsertDto> kartRows = fixture.Invoke<ICollection<KartInsertDto>>("CreateKartRows", report.ReportHeader, report.ReportData, fixture.Current);
        Assert.Equal(report.ReportData.Count(), kartRows.Count);
        Assert.Equal(expectedPayable, kartRows.Sum(row => row.Sum));
        Assert.All(kartRows, row => Assert.Equal(expectedPayable, row.TotalServicesAmount));
        const string billId = "5562853516313";
        GhestInsertDto ghest = fixture.Invoke<GhestInsertDto>("CreateGhestRow", report.ReportHeader, fixture.Current, billId);
        Assert.Equal(expectedPayable, ghest.Payable);
        Assert.Equal(expectedPayable < 0 ? "" : TransactionIdGenerator.GeneratePaymentId(expectedPayable, billId, $"{CommonLiterals.BranchPayIdUniqueCode}00"), ghest.PaymentId);
    }

    [Theory]
    [InlineData(1, SewageStateEnum.Must, false, "sale")]
    [InlineData(2, SewageStateEnum.Must, false, "after")]
    [InlineData(1, SewageStateEnum.Must, true, "blocked")]
    [InlineData(2, SewageStateEnum.None, false, "blocked")]
    [InlineData(3, SewageStateEnum.Cannot, false, "invalid")]
    public async Task PublicEntryPreservesDispatchAndSewageValidation(int group, SewageStateEnum state, bool removeSewage, string outcome)
    {
        Fixture fixture = new(group, state);
        if (removeSewage) fixture.Current.s1 = 0;
        // No real connection string is configured. A blank bill ID must fail before any SQL.
        Task calculate() => fixture.Service.CalculationRequestAsync(fixture.Current.TrackNumber, 666, CancellationToken.None);
        if (outcome == "blocked")
        {
            await Assert.ThrowsAsync<AfterSaleException>(calculate);
            Assert.Equal(new[] { "tracking", "moshtrak", "sewage" }, fixture.Calls);
        }
        else if (outcome == "invalid")
        {
            await Assert.ThrowsAsync<InvalidTrackingException>(calculate);
            Assert.Equal(new[] { "tracking", "moshtrak", "sewage" }, fixture.Calls);
        }
        else
        {
            await Assert.ThrowsAsync<InvalidBillIdException>(calculate);
            Assert.Equal(outcome == "sale" ? new[] { "tracking", "moshtrak", "sewage", "mother", "sale", "discount" } :
                new[] { "tracking", "moshtrak", "sewage", "member", "previous", "services", "after", "discount" }, fixture.Calls);
        }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task MissingHistoricalSewageDataUsesPreviousMemberWaterDimensions(bool hasPrevious)
    {
        Fixture fixture = new(group: 2, hasPrevious: hasPrevious, serviceIds: [3]);
        fixture.Previous.SewageDomesticUnit = 0;
        fixture.Previous.SewageContractualCapacity = 0;
        await Assert.ThrowsAsync<InvalidBillIdException>(() => fixture.Service.CalculationRequestAsync(fixture.Current.TrackNumber, 666, CancellationToken.None));
        AfterSaleInputDto input = Assert.IsType<AfterSaleInputDto>(fixture.CalculationInput);
        Assert.Equal(4, input.PreviousData.SewageDomesticUnit);
        Assert.Equal(11, input.CurrentData.SewageDomesticUnit);
        Assert.Equal(9, input.CurrentData.SewageContractualCapacity);
    }

    [Fact]
    public async Task NameChangeDoesNotRequireIndependentSewageData()
    {
        Fixture fixture = new(group: 2, hasPrevious: false, serviceIds: [5]);
        fixture.Current.s4 = 1;
        fixture.Current.s1 = 0;
        fixture.Current.SewageDomesticUnit = 0;
        fixture.Current.SewageCommercialUnit = 0;
        fixture.Current.SewageOtherUnit = 0;
        fixture.Current.SewageContractualCapacity = 0;
        await Assert.ThrowsAsync<InvalidBillIdException>(() => fixture.Service.CalculationRequestAsync(fixture.Current.TrackNumber, 666, CancellationToken.None));
        AfterSaleInputDto input = Assert.IsType<AfterSaleInputDto>(fixture.CalculationInput);
        Assert.Equal(new[] { 5 }, input.CompanyServiceIds);
        Assert.Equal(0, input.PreviousData.SewageDomesticUnit);
        Assert.Equal(0, input.CurrentData.SewageDomesticUnit);
    }

    [Fact]
    public async Task LegacyNonDomesticSewageUsesPreviousWaterCapacityButNotCurrentWaterCapacity()
    {
        Fixture fixture = new(group: 2, hasPrevious: false, serviceIds: [3], member: new MemberInfoGetDto
        {
            MainSiphon = "100", MeterDiameterId = 2, UsageId = 2, ContractualCapacity = 80, CommercialUnit = 3, OtherUnit = 2
        });
        fixture.Current.UsageId = 2;
        fixture.Current.ContractualCapacity = 100;
        fixture.Current.SewageContractualCapacity = 25;
        await Assert.ThrowsAsync<InvalidBillIdException>(() => fixture.Service.CalculationRequestAsync(fixture.Current.TrackNumber, 666, CancellationToken.None));
        AfterSaleInputDto input = Assert.IsType<AfterSaleInputDto>(fixture.CalculationInput);
        Assert.Equal(80, input.PreviousData.SewageContractualCapacity);
        Assert.Equal(3, input.PreviousData.SewageCommertialUnit);
        Assert.Equal(2, input.PreviousData.SewageOtherUnit);
        Assert.Equal(25, input.CurrentData.SewageContractualCapacity);
    }

    [Theory]
    [InlineData(0, 1400)]
    [InlineData(1, 900)]
    [InlineData(2, 900)]
    public async Task BrokerCompanyReportAndInstallmentAgree(int brokerId, long payable)
    {
        Fixture fixture = new();
        fixture.Current.BrokerId = brokerId;
        ReportOutput<SaleAndAfterSaleHeaderOutputDto, SaleAndAfterSaleDataOutputDto> report =
            await fixture.Invoke<Task<ReportOutput<SaleAndAfterSaleHeaderOutputDto, SaleAndAfterSaleDataOutputDto>>>("CalculateSaleAsync", fixture.Current, CancellationToken.None);
        ICollection<KartInsertDto> rows = fixture.Invoke<ICollection<KartInsertDto>>("CreateKartRows", report.ReportHeader, report.ReportData, fixture.Current);
        GhestInsertDto ghest = fixture.Invoke<GhestInsertDto>("CreateGhestRow", report.ReportHeader, fixture.Current, "5562853516313");
        Assert.Equal(payable, report.ReportHeader.FinalAmount);
        Assert.Equal(payable, rows.Sum(row => row.Sum));
        Assert.All(rows, row => Assert.Equal(payable, row.TotalServicesAmount));
        Assert.Equal(payable, ghest.Payable);
    }

    [Fact]
    public async Task PricingOnlyAllowsAssessmentOrRecalculation()
    {
        foreach (TrackingStatusEnum status in Enum.GetValues<TrackingStatusEnum>())
        {
            Fixture fixture = new(status: status);
            Task calculate() => fixture.Service.CalculationRequestAsync(fixture.Current.TrackNumber, 666, CancellationToken.None);
            if (status is TrackingStatusEnum.SetAssessmentResult or TrackingStatusEnum.ReCalculation)
                await Assert.ThrowsAsync<InvalidBillIdException>(calculate);
            else
            {
                await Assert.ThrowsAsync<InvalidTrackingException>(calculate);
                Assert.Equal(new[] { "tracking" }, fixture.Calls);
            }
        }
    }

    [Fact]
    public void KartRowsPreserveReportAmountsAndLegacyFields()
    {
        Fixture fixture = new();
        SaleAndAfterSaleHeaderOutputDto header = new(800, 80, 900, 2);
        SaleAndAfterSaleDataOutputDto[] items = [new(101, "subscription", 1000, 100, 900, 2, "discount", false), new(701, "equipment", -200, -20, 0, 9, "", false)];
        ICollection<KartInsertDto> rows = fixture.Invoke<ICollection<KartInsertDto>>("CreateKartRows", header, items, fixture.Current);
        Assert.Equal(2, rows.Count);
        KartInsertDto row = rows.First();
        Assert.Equal(101, row.AmountItemId);
        Assert.Equal(1000L, row.Amount);
        Assert.Equal(100L, row.DiscountAmount);
        Assert.Equal(900L, row.FinalAmount);
        Assert.Equal(900L, row.FirstInstallment);
        Assert.Equal(900L, row.Sum);
        Assert.Equal(900L, row.TotalServicesAmount);
        Assert.Equal(2, row.DiscountTypeId);
        Assert.Equal(2, row.KartTypeId);
        Assert.Equal(ReportLiterals.RayabOperator, row.Operator);
        Assert.Equal(ReportLiterals.RayabPersian, row.InsertedBy);
        Assert.Equal("00000012345", row.StringTrackNumber);
        Assert.Equal(1, row.InstallmentCount);
        Assert.Equal(701, rows.Last().AmountItemId);
    }

    [Theory]
    [InlineData(-715)]
    [InlineData(0)]
    [InlineData(715)]
    public void GhestPreservesPayableAndPaymentIdRule(long payable)
    {
        Fixture fixture = new();
        const string billId = "5562853516313";
        GhestInsertDto row = fixture.Invoke<GhestInsertDto>("CreateGhestRow", new SaleAndAfterSaleHeaderOutputDto(800, 85, payable, 2), fixture.Current, billId);
        Assert.Equal(payable, row.Payable);
        Assert.Equal(billId, row.BillId);
        Assert.Equal("00000012345", row.StringTrackNumber);
        Assert.Equal(payable < 0 ? "" : TransactionIdGenerator.GeneratePaymentId(payable, billId, $"{CommonLiterals.BranchPayIdUniqueCode}00"), row.PaymentId);
    }

    [Theory]
    [InlineData(0, 0)]
    [InlineData(0, 1)]
    [InlineData(1, 0)]
    [InlineData(1, 1)]
    public async Task SaleExcludesOnlyDiscountsSelectedByS34AndS35(int s34, int s35)
    {
        Fixture fixture = new(realSale: true);
        fixture.Current.s34 = s34;
        fixture.Current.s35 = s35;
        fixture.Current.DiscountTypeId = 1;
        fixture.Current.DiscountCount = 1;
        ReportOutput<SaleAndAfterSaleHeaderOutputDto, SaleAndAfterSaleDataOutputDto> result =
            await fixture.Invoke<Task<ReportOutput<SaleAndAfterSaleHeaderOutputDto, SaleAndAfterSaleDataOutputDto>>>("CalculateSaleAsync", fixture.Current, CancellationToken.None);

        foreach (int id in new[] { 101, 311, 201, 312 })
        {
            SaleAndAfterSaleDataOutputDto row = result.ReportData.Single(item => item.Id == id);
            bool discountAllowed = id is 101 or 311 ? s34 == 0 : s35 == 0;
            Assert.True(row.Amount > 0);
            Assert.Equal(discountAllowed, (row.Discount ?? 0) > 0);
            Assert.Equal(row.Amount - (row.Discount ?? 0), row.FinalAmount);
        }
    }

    [Theory]
    [InlineData(0, 0)]
    [InlineData(0, 1)]
    [InlineData(1, 0)]
    [InlineData(1, 1)]
    public async Task AfterSaleUsesEachSnapshotsOwnDiscountExclusionFlags(int s34, int s35)
    {
        Fixture fixture = new(group: 2);
        fixture.Current.s34 = s34;
        fixture.Current.s35 = s35;
        fixture.Previous.s34 = 1 - s34;
        fixture.Previous.s35 = 1 - s35;
        await fixture.Invoke<Task<ReportOutput<SaleAndAfterSaleHeaderOutputDto, SaleAndAfterSaleDataOutputDto>>>("CalculateAfterSaleAsync", fixture.Current, CancellationToken.None);
        AfterSaleInputDto input = Assert.IsType<AfterSaleInputDto>(fixture.CalculationInput);
        Assert.Equal(s34 == 0, input.CurrentData.IsWaterDiscount);
        Assert.Equal(s35 == 0, input.CurrentData.IsSewageDiscount);
        Assert.Equal(s34 == 1, input.PreviousData.IsWaterDiscount);
        Assert.Equal(s35 == 1, input.PreviousData.IsSewageDiscount);
    }

    private sealed class Fixture
    {
        public readonly List<string> Calls = new();
        public readonly MoshtrakOutputDto Current = new() { ZoneId = 131420, CustomerNumber = 321, TrackNumber = 12345,
            StringTrackNumber = "00000012345", MeterDiameterId = 3, MainSiphon = 125, DomesticUnit = 5, CommercialUnit = 6,
            OtherUnit = 7, SewageDomesticUnit = 11, SewageCommercialUnit = 12, SewageOtherUnit = 13, ContractualCapacity = 8,
            SewageContractualCapacity = 9, UsageId = 1, BlockId = "B", DiscountTypeId = 2, DiscountCount = 1, s1 = 1, s13 = 1, s34 = 1 };
        public readonly MoshtrakOutputDto Previous = new() { MainSiphon = 100, SewageDomesticUnit = 3, SewageContractualCapacity = 6, DiscountCount = 2, DiscountTypeId = 10, s34 = 1 };
        public object? CalculationInput { get; private set; }
        public ICalculationRequestPricingService Service { get; }

        public Fixture(int group = 1, SewageStateEnum state = SewageStateEnum.Must, SaleDataOutputDto[]? afterSaleItems = null, bool realSale = false, MotherShareDto? motherShare = null, TrackingStatusEnum status = TrackingStatusEnum.SetAssessmentResult, bool hasPrevious = true, int[]? serviceIds = null, MemberInfoGetDto? member = null)
        {
            SaleDataOutputDto[] saleItems = [new(101, "subscription", 1000, 100, 900, 2), new(701, "equipment", 500, 0, 500), new(200, "zero", 0, 0, 0)];
            afterSaleItems ??= [new(101, "subscription", 1000, 100, 900, 2), new(701, "equipment", -200, -20, 0, 9), new(201, "discount change", 0, -50, 50, 2)];
            Type mappingType = typeof(IMoshtrakService).Assembly.GetType("Aban360.ClaimPool.Application.Features.Request.Handler.Commands.Create.Implementations.MoshtrakService")!;
            IMoshtrakService mapping = (IMoshtrakService)Activator.CreateInstance(mappingType, Proxy<IT9QueryService>((_, _) =>
            { Calls.Add("services"); return Task.FromResult<IEnumerable<NumericDictionary>>((serviceIds ?? [77]).Select(id => new NumericDictionary(id, $"Service {id}"))); }))!;
            Type pricingType = typeof(ICalculationRequestPricingService).Assembly.GetType("Aban360.CalculationPool.Application.Features.Sale.Services.CalculationRequestPricingService")!;
            Service = (ICalculationRequestPricingService)Activator.CreateInstance(pricingType,
                Proxy<ISaleGetHandler>((_, args) => { Calls.Add("sale"); CalculationInput = args[0]; return realSale ? SaleCalculationReadabilityTests.CreateHandler(state, false).Handle((SaleInputDto)args[0]!, (CancellationToken)args[1]!) : Task.FromResult(new ReportOutput<SaleHeaderOutputDto, SaleDataOutputDto>("sale", new(), saleItems)); }),
                Proxy<IAfterSaleGetHandler>((_, args) => { Calls.Add("after"); CalculationInput = args[0]; return Task.FromResult(new FlatReportOutput<SaleHeaderOutputDto, AfterSaleDataOutputDto>("after", new(), new([new(101, "old", 5000, 0, 5000)], [new(101, "new", 6000, 0, 6000)], afterSaleItems))); }),
                Proxy<ITrackingQueryService>((_, _) => { Calls.Add("tracking"); return Task.FromResult(new TrackingOutputDto { ZoneId = Current.ZoneId, TrackNumber = Current.TrackNumber, ServiceGroupId = group, StatusId = (int)status, BillId = "" }); }),
                Proxy<IMoshtrakQueryService>((method, _) =>
                {
                    if (method.Name == "GetPreviousFinalizedCalculationAsync")
                    {
                        Calls.Add("previous");
                        return Task.FromResult<MoshtrakOutputDto?>(hasPrevious ? Previous : null);
                    }
                    Calls.Add("moshtrak");
                    return Task.FromResult<IEnumerable<MoshtrakOutputDto>>([Current]);
                }),
                Proxy<ICommonMemberQueryService>((_, _) => { Calls.Add("member"); return Task.FromResult<MemberInfoGetDto?>(member ?? new() { MeterDiameterId = 2, MainSiphon = "100", DomesticUnit = 4, UsageId = 1, DiscountCount = 5, DiscountId = 3 }); }),
                Proxy<IT15QueryService>((_, _) => { Calls.Add("discount"); return Task.FromResult<IEnumerable<NumericDictionary>>([new(2, "discount")]); }),
                mapping,
                Proxy<IT51QueryService>((_, _) => { Calls.Add("sewage"); return Task.FromResult(state); }),
                new ConfigurationBuilder().Build(),
                Proxy<IMotherQueryService>((method, args) =>
                {
                    Assert.Equal("GetInheritedShareAsync", method.Name);
                    Assert.Equal(Current.StringTrackNumber, args[0]);
                    Assert.Equal(Current.ZoneId, args[1]);
                    Calls.Add("mother");
                    return Task.FromResult(motherShare);
                }))!;
        }

        public T Invoke<T>(string name, params object[] args) => (T)Service.GetType().GetMethod(name, BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(Service, args)!;
    }

    private static T Proxy<T>(Func<MethodInfo, object?[], object> call) where T : class
    {
        T instance = DispatchProxy.Create<T, AfterSaleQueryProxy>();
        ((AfterSaleQueryProxy)(object)instance).Call = call;
        return instance;
    }
}
