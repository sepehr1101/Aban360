using Aban360.OldCalcPool.Application.Caching;
using Aban360.OldCalcPool.Domain.Features.Rules.Dto.Queries;
using Aban360.OldCalcPool.Persistence.Features.Rules.Queries.Contracts;
using Microsoft.Extensions.Caching.Memory;
using Xunit;

public sealed class OldTariffCacheTests
{
    [Fact]
    public async Task AggregatedRatesAreIsolatedByZoneUsageDatesAndConsumptionBand()
    {
        using MemoryCache cache = new(new MemoryCacheOptions());
        RateSource source = new();
        NerkhCacheService service = new(cache, source);
        NerkhByConsumptionInputDto baseline = new(131420, 1, "1405/04/01", "1405/04/31", 20);
        NerkhByConsumptionInputDto[] differentRequests =
        [
            baseline with { ZoneId = 131421 },
            baseline with { UsageId = 2 },
            baseline with { PreviousDateJalali = "1405/04/02" },
            baseline with { CurrentDateJalali = "1405/04/30" },
            baseline with { AverageConsumption = 20.01 }
        ];

        Assert.Equal(1, Assert.Single((await service.GetWithAggregatedNerkh(baseline)).Item1).Id);
        for (int i = 0; i < differentRequests.Length; i++)
        {
            Assert.Equal(i + 2, Assert.Single((await service.GetWithAggregatedNerkh(differentRequests[i])).Item1).Id);
        }
        Assert.Equal(1, Assert.Single((await service.GetWithAggregatedNerkh(baseline with { })).Item1).Id);
        Assert.Equal(new[] { baseline }.Concat(differentRequests), source.AggregatedRequests);
    }

    [Fact]
    public async Task DirectAndAggregatedRatesHaveSeparateCacheEntries()
    {
        using MemoryCache cache = new(new MemoryCacheOptions());
        RateSource source = new();
        NerkhCacheService service = new(cache, source);
        NerkhByConsumptionInputDto input = new(131420, 1, "1405/04/01", "1405/04/31", 20);

        Assert.Equal(99, Assert.Single((await service.Get(input)).Item1).Id);
        Assert.Equal(1, Assert.Single((await service.GetWithAggregatedNerkh(input)).Item1).Id);
        Assert.Equal(99, Assert.Single((await service.Get(input)).Item1).Id);
        Assert.Equal(1, Assert.Single((await service.GetWithAggregatedNerkh(input)).Item1).Id);
        Assert.Equal(input, Assert.Single(source.AggregatedRequests));
        Assert.Equal(input, Assert.Single(source.DirectRequests));
    }

    private sealed class RateSource : INerkhGetByConsumptionService
    {
        public List<NerkhByConsumptionInputDto> DirectRequests { get; } = [];
        public List<NerkhByConsumptionInputDto> AggregatedRequests { get; } = [];

        public Task<(IEnumerable<NerkhGetDto>, IEnumerable<AbAzadFormulaDto>, IEnumerable<ZaribGetDto>, int)>
            Get(NerkhByConsumptionInputDto input)
        {
            DirectRequests.Add(input);
            return Task.FromResult<(IEnumerable<NerkhGetDto>, IEnumerable<AbAzadFormulaDto>, IEnumerable<ZaribGetDto>, int)>(
                ([new NerkhGetDto { Id = 99 }], [], [], 20));
        }

        public Task<(IEnumerable<NerkhGetDto>, IEnumerable<AbAzadFormulaDto>, IEnumerable<ZaribGetDto>, int, IEnumerable<NerkhGetDto>)>
            GetWithAggregatedNerkh(NerkhByConsumptionInputDto input)
        {
            AggregatedRequests.Add(input);
            return Task.FromResult<(IEnumerable<NerkhGetDto>, IEnumerable<AbAzadFormulaDto>, IEnumerable<ZaribGetDto>, int, IEnumerable<NerkhGetDto>)>(
                ([new NerkhGetDto { Id = AggregatedRequests.Count }], [], [], 20, []));
        }
    }
}
