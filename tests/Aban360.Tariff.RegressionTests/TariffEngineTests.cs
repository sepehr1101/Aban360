using System.Reflection;
using Aban360.CalculationPool.Domain.Constants;
using Aban360.CalculationPool.Domain.Features.Bill.Dtos.Commands;
using Aban360.CalculationPool.Domain.Features.Bill.Entities;
using Aban360.CalculationPool.Domain.Features.Rule.Dto.Queries;
using Aban360.CalculationPool.Domain.Features.Rule.Entities;
using Aban360.CalculationPool.Domain.Features.Rule.Entties;
using Aban360.CalculationPool.Domain.Features.Sale.Dto.Input;
using Aban360.CalculationPool.Domain.Features.Sale.Dto.Output;
using Aban360.Common.Exceptions;
using Aban360.OldCalcPool.Domain.Features.Rules.Dto.Queries;
using FluentValidation;
using Xunit;

public sealed partial class TariffEngineTests
{
    [Theory]
    [InlineData(TankerWaterSaleStateEnum.WithoutTanker, 131302, 131302, 60, 0)]
    [InlineData(TankerWaterSaleStateEnum.WithTanker, 131302, 131302, 60, 500)]
    [InlineData(TankerWaterSaleStateEnum.Nomads, 144411, 134411, 120, 0)]
    public async Task TankerBindsZoneAndSaleCoefficientsAndChargesDeliveryOnlyWhenRequested(
        TankerWaterSaleStateEnum saleState, int zone, int tariffZone, int water, int delivery)
    {
        List<int> tariffZones = [];
        List<int> distances = [];
        object engine = CreateEngine("TankerCalculationBaseService", (method, arguments) =>
        {
            Type resultType = method.ReturnType.GetGenericArguments().Single();
            if (resultType == typeof(TankerTariffGetDto) || resultType == typeof(ZaribGetDto))
                tariffZones.Add(Assert.IsType<int>(arguments[0]));
            if (resultType == typeof(TankerWaterDistanceTariffOutputDto))
                distances.Add(Assert.IsType<int>(arguments[0]));
            if (resultType == typeof(TankerTariffGetDto))
                return Task.FromResult(new TankerTariffGetDto { WaterFormula = "M*SS*C*K", CommonSS = 2, NomandSS = 4 });
            if (resultType == typeof(ZaribGetDto)) return Task.FromResult(new ZaribGetDto { Zb = 3 });
            if (resultType == typeof(ZaribCQueryDto)) return Task.FromResult(new ZaribCQueryDto { C = 2 });
            if (resultType == typeof(TankerWaterDistanceTariffOutputDto))
                return Task.FromResult(new TankerWaterDistanceTariffOutputDto { Amount = 100 });
            throw new InvalidOperationException(method.ToString());
        });

        TankerWaterCalculationOutputDto result = await Calculate<TankerWaterCalculationOutputDto>(engine,
            new TankerWaterCalculationInputDto { ZoneId = zone, Distance = 12, Consumption = 5, SaleState = saleState }, "09120000000");

        Assert.Equal(new[] { tariffZone, tariffZone }, tariffZones);
        Assert.Equal(delivery > 0 ? new[] { 12 } : Array.Empty<int>(), distances);
        Assert.Equal(water, result.Water);
        Assert.Equal(delivery, result.Delivery);
        Assert.Equal(10000m, result.Budget);
        Assert.Equal("09120000000", result.MobileNumber);
        Assert.Equal((result.Water + result.Budget + result.HotSeason) * 0.1m, result.Tax);
        Assert.Equal(result.Water + result.Budget + result.HotSeason + result.Delivery + result.Tax, result.Final);
    }

    [Theory]
    [InlineData(120, 20, 40)]
    [InlineData(100, 0, 0)]
    [InlineData(108, 8, 16)]
    public async Task IntervalEngineUsesReadingDatesAndOnlyApplicableTariffConditions(int current, int consumption, int amount)
    {
        Tariff[] tariffs = [
            new() { Condition = "1=1", Formula = "(CurrentWaterMeterNumber-PreviousWaterMeterNumber)*Rate",
                Offering = new Offering { Title = "Water" }, LineItemType = new LineItemType { Title = "Usage" } },
            new() { Condition = "1=0", Formula = "1000" }
        ];
        tariffs[0].ToDateJalali = tariffs[1].FromDateJalali = "1405/02/06";
        object engine = CreateEngine("BaseIntervalTariffEngine", (method, arguments) =>
        {
            Assert.Equal("1405/02/01", arguments[0]);
            Assert.Equal("1405/02/11", arguments[1]);
            Type resultType = method.ReturnType.GetGenericArguments().Single();
            if (resultType == typeof(ICollection<Tariff>)) return Task.FromResult<ICollection<Tariff>>(tariffs);
            if (resultType == typeof(ICollection<TariffConstant>))
                return Task.FromResult<ICollection<TariffConstant>>([new() { Key = "Rate", Value = "2", Condition = "1=1" }]);
            throw new InvalidOperationException(method.ToString());
        });

        Tuple<ConsumptionInfo, List<IntervalCalculationResult>> result =
            await Calculate<Tuple<ConsumptionInfo, List<IntervalCalculationResult>>>(engine, ImaginaryInput(current), CancellationToken.None);

        Assert.Equal(consumption, result.Item1.Consumption);
        Assert.Equal(10, result.Item1.Duration);
        Assert.Equal(consumption / 10d, result.Item1.DailyAverageConsumption);
        IntervalCalculationResult item = Assert.Single(result.Item2);
        Assert.Equal("1405/02/01", item.FromDate);
        Assert.Equal(5, item.Duration);
        Assert.Equal(consumption / 2d, item.Consumption);
        Assert.Equal(amount, item.Amount);
    }

    [Fact]
    public async Task IntervalEngineRejectsInvalidInputBeforeQueryingTariffs()
    {
        InlineValidator<TariffTestImaginaryInput> validator = new();
        validator.RuleFor(input => input.CurrentWaterMeterNumber).GreaterThan(input => input.PreviousWaterMeterNumber)
            .WithMessage("Current reading must exceed the previous reading.");
        object engine = CreateEngine("BaseIntervalTariffEngine",
            (method, _) => throw new InvalidOperationException($"Unexpected query: {method.Name}"), validator);

        CustomValidationException error = await Assert.ThrowsAsync<CustomValidationException>(() =>
            Calculate<Tuple<ConsumptionInfo, List<IntervalCalculationResult>>>(engine, ImaginaryInput(99), CancellationToken.None));
        Assert.Equal("خطا : Current reading must exceed the previous reading.", error.Message);
    }

    private static TariffTestImaginaryInput ImaginaryInput(int current) => new()
    {
        PreviousWaterMeterNumber = 100,
        CurrentWaterMeterNumber = current,
        PreviousWaterMeterDate = "1405/02/01",
        CurrentWaterMeterDate = "1405/02/11"
    };

    private static object CreateEngine(string name, Func<MethodInfo, object?[], object> respond,
        IValidator<TariffTestImaginaryInput>? imaginaryValidator = null)
    {
        Type engine = Assembly.Load("Aban360.CalculationPool.Application")
            .GetType("Aban360.CalculationPool.Application.Features.Base." + name, throwOnError: true)!;
        ConstructorInfo constructor = engine.GetConstructors().Single();
        object Dependency(ParameterInfo parameter)
        {
            if (parameter.ParameterType == typeof(IValidator<TariffTestInput>)) return new InlineValidator<TariffTestInput>();
            if (parameter.ParameterType == typeof(IValidator<TariffTestImaginaryInput>))
                return imaginaryValidator ?? new InlineValidator<TariffTestImaginaryInput>();
            object proxy = DispatchProxy.Create(parameter.ParameterType, typeof(QueryStub));
            ((QueryStub)proxy).Respond = respond;
            return proxy;
        }
        return constructor.Invoke(constructor.GetParameters().Select(Dependency).ToArray());
    }

    private static Task<T> Calculate<T>(object engine, object input, object? secondArgument)
    {
        MethodInfo method = engine.GetType().GetMethod("Calculate", [input.GetType(), secondArgument?.GetType() ?? typeof(string)])!;
        return (Task<T>)method.Invoke(engine, [input, secondArgument])!;
    }

    public class QueryStub : DispatchProxy
    {
        public Func<MethodInfo, object?[], object> Respond { get; set; } = null!;

        protected override object Invoke(MethodInfo? targetMethod, object?[]? args) => Respond(targetMethod!, args ?? []);
    }
}
