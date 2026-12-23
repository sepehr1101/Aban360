using System.Reflection;
using Aban360.CalculationPool.Application.Features.Sale.Handlers.Queries.Contracts;
using Aban360.CalculationPool.Application.Features.Sale.Validations;
using Aban360.CalculationPool.Domain.Features.Sale.Dto.Input;
using Aban360.CalculationPool.Domain.Features.Sale.Dto.Output;
using Aban360.ClaimPool.Domain.Constants;
using Aban360.Common.BaseEntities;
using Aban360.OldCalcPool.Domain.Features.Rules.Dto.Queries;
using FluentValidation;
using Xunit;

public class SaleCalculationReadabilityTests
{
    [Fact]
    public async Task CurrentSaleRulesPreserveAmountsItemOrderAndBrokerTotals()
    {
        // Independent expected amounts for fixed tariffs. Preserve existing usage classifications,
        // including the different classifications for Article 11, subscription and discounts.
        foreach (UsageEnum usage in Enum.GetValues<UsageEnum>())
        foreach (int zone in new[] { 140000, 140001 })
        foreach (short? siphon in new short?[] { null, 0, 100, 125, 150, 200, 3 })
        foreach (bool broker in new[] { false, true })
        foreach (int discount in new[] { 0, 1, 10, 15, 999 })
        foreach (bool article11 in new[] { false, true })
        {
            SaleInputDto input = new()
            {
                ZoneId = zone, UsageId = (int)usage, WaterDiameterId = 2, SiphonDiameterId = siphon,
                DomesticUnit = 3, ContractualCapacity = 5, CommertialUnit = 2,
                SewageDomesticUnit = 2, SewageContractualCapacity = 7, SewageCommertialUnit = 4,
                HasWaterArticle11 = article11, HasSewageArticle11 = article11,
                HasWaterBroker = broker, DiscountTypeId = discount, DiscountCount = 1,
                IsWaterDiscount = true, IsSewageDiscount = true
            };
            ISaleGetHandler handler = CreateHandler(SewageStateEnum.Must, broker);
            ReportOutput<SaleHeaderOutputDto, SaleDataOutputDto> actual = await handler.Handle(input, CancellationToken.None);
            List<SaleDataOutputDto> expected = Expected(input, SewageStateEnum.Must);
            Assert.Equal(expected, actual.ReportData.ToList());
            AssertHeader(actual.ReportHeader, expected, broker);
        }
    }

    [Theory]
    [InlineData(SewageStateEnum.None, false)]
    [InlineData(SewageStateEnum.Cannot, true)]
    [InlineData(SewageStateEnum.Must, true)]
    public async Task Article2UsesUndiscountedWaterSubscriptionAndBrokerCanBeResolved(SewageStateEnum state, bool broker)
    {
        SaleInputDto input = new()
        {
            ZoneId = 140000, WaterDiameterId = 2, UsageId = (int)UsageEnum.Domestic,
            DomesticUnit = 3, DiscountTypeId = 1, DiscountCount = 1, IsWaterDiscount = true,
            HasWaterArticle11 = true
        };
        ISaleGetHandler handler = CreateHandler(state, broker);
        List<SaleDataOutputDto> expected = Expected(input, state);
        ReportOutput<SaleHeaderOutputDto, SaleDataOutputDto> actual = await handler.Handle(input, CancellationToken.None);
        Assert.Equal(expected, actual.ReportData.ToList());
        AssertHeader(actual.ReportHeader, expected, broker);
        ReportOutput<SaleHeaderReportOutputDto, SaleDataOutputDto> report = await handler.ReportHandle(input, CancellationToken.None);
        Assert.Equal(expected, report.ReportData.ToList());
        Assert.Equal(actual.ReportHeader.PayableAmount, report.ReportHeader.PayableAmount);
        Assert.Equal(actual.ReportHeader.CompanyDiscountAmount, report.ReportHeader.CompanyDiscountAmount);
    }

    [Fact]
    public async Task ZeroSewageUnitsCannotCauseDivisionByZero()
    {
        SaleInputDto input = new()
        {
            ZoneId = 131420, WaterDiameterId = 2, SiphonDiameterId = 100,
            UsageId = 1, DomesticUnit = 2, SewageDomesticUnit = 0,
            HasSewageArticle11 = true, DiscountTypeId = 1, DiscountCount = 1,
            IsSewageDiscount = true
        };
        ReportOutput<SaleHeaderOutputDto, SaleDataOutputDto> result = await CreateHandler(SewageStateEnum.Must, false).Handle(input, CancellationToken.None);
        Assert.All(result.ReportData.Where(row => row.Id is 201 or 312), row =>
        {
            Assert.Equal(0L, row.Discount);
            Assert.Equal(row.Amount, row.FinalAmount);
        });
    }

    private static List<SaleDataOutputDto> Expected(SaleInputDto input, SewageStateEnum state)
    {
        bool sewage = input.SiphonDiameterId > 0;
        bool domesticArticle = input.UsageId is 1 or 3 or 34;
        List<SaleDataOutputDto> items = new();
        Add(100, 1012); Add(701, 2012);
        if (sewage)
        {
            int diameter = input.SiphonDiameterId switch { 100 => 1, 125 => 2, 150 => 3, 200 => 4, _ => input.SiphonDiameterId.Value };
            Add(200, 1000 + diameter); Add(702, 2000 + diameter);
        }
        if (input.ZoneId <= 140000)
        {
            long water = input.UsageId == 3 ? 1103L * input.DomesticUnit + 2207L * input.ContractualCapacity : domesticArticle ? 1103L * input.DomesticUnit : 2207L * input.ContractualCapacity;
            long? waste = input.UsageId == 3 ? 3301L * input.SewageDomesticUnit + 4409L * input.SewageContractualCapacity : domesticArticle ? 3301L * input.SewageDomesticUnit : 4409L * input.SewageContractualCapacity;
            Add(311, input.HasWaterArticle11 ? water : 0);
            if (sewage) Add(312, input.HasSewageArticle11 ? waste : 0);
        }
        long waterDomestic = 100003L * input.DomesticUnit;
        long waterNonDomestic = (long)(1.2345f * 285000 * input.ContractualCapacity) + 1140000 * input.CommertialUnit;
        long wasteDomestic = 100003L * input.SewageDomesticUnit;
        long wasteNonDomestic = (long)(1.2345f * 285000 * input.SewageContractualCapacity) + 1140000 * input.SewageCommertialUnit;
        long waterSubscription = input.UsageId switch { 1 => waterDomestic, 2 => waterDomestic + waterNonDomestic, _ => waterNonDomestic };
        long wasteSubscription = input.UsageId switch { 1 => (long)(wasteDomestic * 0.7f), 2 => (long)(wasteDomestic * 0.7f + wasteNonDomestic), _ => (long)(wasteNonDomestic * 1f) };
        Add(101, waterSubscription);
        if (sewage) Add(201, wasteSubscription);
        else
        {
            long amount = state == SewageStateEnum.None ? 0 : (long)(waterSubscription * 0.1f);
            items.Add(new SaleDataOutputDto(79, "تبصره 2", amount, 0, amount));
        }
        return items;

        void Add(short id, long? amount)
        {
            SaleDataOutputDto item = new(id, $"Offering {id}", amount, null, amount);
            float rate = input.DiscountTypeId switch { 1 => 1f, 10 => 0.5f, 15 => 0.7f, _ => 0f };
            bool water = id is 101 or 311;
            bool waste = id is 201 or 312;
            if (rate > 0 && input.UsageId is 1 or 3 && ((water && input.IsWaterDiscount) || (waste && input.IsSewageDiscount)))
            {
                int units = water ? input.DomesticUnit : input.SewageDomesticUnit;
                item.Discount = (long)(item.Amount / units * input.DiscountCount.Value * rate);
                item.FinalAmount = item.Amount - item.Discount.Value;
                item.DiscountTypeId = input.DiscountTypeId.Value;
            }
            items.Add(item);
        }
    }

    private static void AssertHeader(SaleHeaderOutputDto header, List<SaleDataOutputDto> items, bool broker)
    {
        List<SaleDataOutputDto> company = items.Where(i => !broker || i.Id != 701).ToList();
        Assert.Equal(broker, header.HasBroker);
        Assert.Equal(broker ? items.Single(i => i.Id == 701).Amount : 0, header.BrokerAmount);
        Assert.Equal(broker ? 1 : 0, header.BrokerItemCount);
        Assert.Equal(company.Sum(i => i.Amount), header.CompanyAmount);
        Assert.Equal(company.Sum(i => i.Discount), header.CompanyDiscountAmount);
        Assert.Equal(company.Sum(i => i.FinalAmount), header.CompanyFinalAmount);
        Assert.Equal(company.Count, header.CompanyItemCount);
        Assert.Equal(items.Sum(i => i.Amount), header.SumAmount);
        Assert.Equal(items.Sum(i => i.FinalAmount), header.PayableAmount);
        Assert.Equal(items.Count, header.ItemCount);
    }

    internal static ISaleGetHandler CreateHandler(SewageStateEnum state, bool broker)
    {
        Type implementation = typeof(ISaleGetHandler).Assembly.GetType("Aban360.CalculationPool.Application.Features.Sale.Handlers.Queries.Implementations.SaleGetHandler", throwOnError: true)!;
        ConstructorInfo constructor = implementation.GetConstructors().Single();
        object[] dependencies = constructor.GetParameters().Select(parameter =>
        {
            if (parameter.ParameterType == typeof(IValidator<SaleInputDto>)) return (object)new SaleValidator();
            SaleCalculationQueryProxy proxy = (SaleCalculationQueryProxy)DispatchProxy.Create(parameter.ParameterType, typeof(SaleCalculationQueryProxy));
            proxy.State = state;
            proxy.Broker = broker;
            return proxy;
        }).ToArray();
        return (ISaleGetHandler)constructor.Invoke(dependencies);
    }
}

public class SaleCalculationQueryProxy : DispatchProxy
{
    public SewageStateEnum State { get; set; }
    public bool Broker { get; set; }

    protected override object Invoke(MethodInfo? method, object?[]? args)
    {
        if (method!.Name is "ZoneValidation" or "ZoneWithBlockValidation") return Task.FromResult(true);
        if (method.Name == "GetSewageState") return Task.FromResult(State);
        if (method.ReturnType == typeof(Task<Article11OutputDto>)) return Task.FromResult(new Article11OutputDto
        {
            DomesticWaterAmount = 1103, NonDomesticWaterAmount = 2207, DomesticSewageAmount = 3301, NonDomesticSewageAmount = 4409
        });
        if (method.ReturnType == typeof(Task<InstallationAndEquipmentOutputDto>))
        {
            InstallationAndEquipmentGetDto input = (InstallationAndEquipmentGetDto)args![0]!;
            int diameter = input.DiameterId ?? 0;
            int waterExtra = input.IsWater ? 10 : 0;
            return Task.FromResult(new InstallationAndEquipmentOutputDto { InstallationAmount = 1000 + diameter + waterExtra, EquipmentAmount = 2000 + diameter + waterExtra });
        }
        if (method.ReturnType == typeof(Task<NumericDictionary>)) return Task.FromResult(new NumericDictionary((short)args![0]!, $"Offering {args[0]}"));
        if (method.ReturnType == typeof(Task<EquipmentBrokerOutputDto>)) return Task.FromResult(new EquipmentBrokerOutputDto { Id = Broker ? 1 : 0 });
        if (method.ReturnType == typeof(Task<AdjustmentFactorGetDto>)) return Task.FromResult(new AdjustmentFactorGetDto { Price = 100003, AdjustmentFactor = 1.2345f });
        throw new InvalidOperationException($"Unexpected query: {method.DeclaringType}.{method.Name}");
    }
}
