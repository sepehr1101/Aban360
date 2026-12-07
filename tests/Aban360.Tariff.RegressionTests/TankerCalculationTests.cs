using Aban360.CalculationPool.Domain.Constants;
using Aban360.CalculationPool.Domain.Exceptions;
using Aban360.CalculationPool.Domain.Features.Rule.Dto.Queries;
using Aban360.CalculationPool.Domain.Features.Sale.Dto.Input;
using Aban360.CalculationPool.Domain.Features.Sale.Dto.Output;
using Aban360.OldCalcPool.Domain.Features.Rules.Dto.Queries;
using DNTPersianUtils.Core;
using Xunit;

public sealed partial class TariffEngineTests
{
    [Theory]
    [InlineData(TankerWaterSaleStateEnum.WithTanker, 0, 10, 150, 0, 0, 0)]
    [InlineData(TankerWaterSaleStateEnum.WithTanker, 3, 0, 0, 1125, 6000, 0)]
    [InlineData(TankerWaterSaleStateEnum.WithTanker, 3, 18, 150, 1125, 6000, 450)]
    [InlineData(TankerWaterSaleStateEnum.WithoutTanker, 3, 18, 150, 1125, 6000, 0)]
    [InlineData(TankerWaterSaleStateEnum.Nomads, 3, 18, 150, 375, 6000, 0)]
    [InlineData(TankerWaterSaleStateEnum.WithTanker, 3, 18, 1000000000, 1125, 6000, 3000000000L)]
    public async Task TankerCalculatesFractionalRatesAndKeepsDeliveryOutsideVat(
        TankerWaterSaleStateEnum state, int volume, int distance, long distanceRate,
        int waterCents, int budget, long delivery)
    {
        List<(int Distance, string Date)> deliveryQueries = [];
        List<string> coefficientDates = [];
        object engine = CreateEngine("TankerCalculationBaseService", (method, args) =>
        {
            Type resultType = method.ReturnType.GetGenericArguments().Single();
            if (resultType == typeof(ZaribCQueryDto))
            {
                coefficientDates.Add(Assert.IsType<string>(args[0]));
                return Task.FromResult(new ZaribCQueryDto { C = 5 });
            }
            if (resultType == typeof(ZaribGetDto))
            {
                Assert.Equal(134411, args[0]);
                coefficientDates.Add(Assert.IsType<string>(args[1]));
                return Task.FromResult(new ZaribGetDto { Zb = 0.5m });
            }
            if (resultType == typeof(TankerTariffGetDto))
            {
                Assert.Equal(134411, args[0]);
                return Task.FromResult(new TankerTariffGetDto { WaterFormula = "M*SS*C*K", CommonSS = 1.5f, NomandSS = 0.5f });
            }
            if (resultType == typeof(TankerWaterDistanceTariffOutputDto))
            {
                deliveryQueries.Add((Assert.IsType<int>(args[0]), Assert.IsType<string>(args[1])));
                return Task.FromResult(new TankerWaterDistanceTariffOutputDto { Amount = distanceRate });
            }
            throw new InvalidOperationException(method.ToString());
        });

        string before = DateTime.Now.ToShortPersianDateString();
        TankerWaterCalculationOutputDto result = await Calculate<TankerWaterCalculationOutputDto>(engine,
            new TankerWaterCalculationInputDto { ZoneId = 144411, Distance = distance, Consumption = volume, SaleState = state }, null);
        string after = DateTime.Now.ToShortPersianDateString();

        Assert.Equal(2, coefficientDates.Count);
        Assert.All(coefficientDates, date => Assert.Contains(date, new[] { before, after }));
        if (state == TankerWaterSaleStateEnum.WithTanker)
        {
            (int queriedDistance, string date) = Assert.Single(deliveryQueries);
            Assert.Equal(distance, queriedDistance);
            Assert.Contains(date, new[] { before, after });
        }
        else
        {
            Assert.Empty(deliveryQueries);
        }
        decimal water = waterCents / 100m;
        Assert.Equal(water, result.Water);
        Assert.Equal(budget, result.Budget);
        Assert.Equal(delivery, result.Delivery);
        Assert.Null(result.MobileNumber);
        Assert.Contains(result.HotSeason, new[] { before, after }.Select(date =>
            string.CompareOrdinal(date[5..], "03/01") >= 0 && string.CompareOrdinal(date[5..], "06/31") <= 0
                ? water * 0.2m : 0m));
        Assert.Equal((water + budget + result.HotSeason) / 10m, result.Tax);
        Assert.Equal(water + budget + result.HotSeason + delivery + result.Tax, result.Final);
    }

    [Theory]
    [InlineData(0, 1025, 12075)]
    [InlineData(50, 1075, 12625)]
    public void TankerTotalIncludesTheSeasonalChargeAndItsVat(int hotSeason, int taxTenths, int totalTenths)
    {
        TankerWaterCalculationOutputDto result = new(null, null, null, null, 25m, 1000m, 80m, hotSeason);
        Assert.Equal(taxTenths / 10m, result.Tax);
        Assert.Equal(totalTenths / 10m, result.Final);
    }

    [Theory]
    [InlineData("M*(")]
    [InlineData("M+")]
    public async Task TankerRejectsInvalidTariffFormulas(string formula)
    {
        object engine = CreateEngine("TankerCalculationBaseService", (method, _) =>
        {
            Type resultType = method.ReturnType.GetGenericArguments().Single();
            if (resultType == typeof(TankerTariffGetDto))
                return Task.FromResult(new TankerTariffGetDto { WaterFormula = formula, CommonSS = 1 });
            if (resultType == typeof(ZaribGetDto)) return Task.FromResult(new ZaribGetDto { Zb = 1 });
            if (resultType == typeof(ZaribCQueryDto)) return Task.FromResult(new ZaribCQueryDto { C = 1 });
            throw new InvalidOperationException(method.ToString());
        });

        await Assert.ThrowsAsync<ExpressionValidationException>(() => Calculate<TankerWaterCalculationOutputDto>(engine,
            new TankerWaterCalculationInputDto { ZoneId = 131302, Consumption = 5, SaleState = TankerWaterSaleStateEnum.WithoutTanker }, null));
    }
}
