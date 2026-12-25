using System.Reflection;
using Aban360.CalculationPool.Application.Features.Sale.Handlers.Queries.Contracts;
using Aban360.CalculationPool.Application.Features.Sale.Services;
using Aban360.CalculationPool.Domain.Features.Sale.Dto.Input;
using Aban360.CalculationPool.Domain.Features.Sale.Dto.Output;
using Aban360.CalculationPool.Persistence.Features.Sale.Queries.Contracts;
using Aban360.ClaimPool.Domain.Constants;
using Aban360.ClaimPool.Domain.Features.Request.Dto.Queries;
using Aban360.ClaimPool.Persistence.Features.Land.Queries.Contracts;
using Aban360.ClaimPool.Persistence.Features.Request.Queries.Contracts;
using Aban360.Common.ApplicationUser;
using Aban360.Common.BaseEntities;
using Aban360.Common.Db.Services;
using Aban360.Common.Exceptions;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

public sealed class NewSaleComparisonTests
{
    [Fact]
    public async Task ComparesArchivedItemsWithoutWritesAndKeepsFailedBills()
    {
        NewSaleComparisonInputDto input = new() { ZoneId = 131420, FromDate = "1405/01/01", ToDate = "1405/12/29" };
        NewSaleArchivedItemDto[] oldItems =
        [
            Item("00000000101", 101, 100, 1),
            Item("00000000101", 201, 50, 1),
            Item("00000000102", 101, 100, 2),
            Item("00000000103", 101, 100, 3) with { RequestCount = 2 },
            Item("00000000104", 101, null, 4),
            Item("00000000105", 101, 90, 5)
        ];
        List<string> calls = new();
        INewSaleComparisonService service = CreateService((type, method, args) =>
        {
            if (type == typeof(ICommonZoneService))
            {
                Assert.Equal(input.ZoneId, args[1]);
                calls.Add("access");
                return Task.FromResult<IEnumerable<int>>([input.ZoneId]);
            }
            if (type == typeof(INewSaleComparisonQueryService))
            {
                Assert.Same(input, args[0]);
                calls.Add("archive");
                return Task.FromResult<IEnumerable<NewSaleArchivedItemDto>>(oldItems);
            }
            if (type == typeof(IMoshtrakQueryService))
            {
                int id = (int)args[0]!;
                Assert.Equal(input.ZoneId, args[1]);
                calls.Add($"request-{id}");
                return Task.FromResult(new MoshtrakOutputDto
                {
                    Id = id, StringTrackNumber = (100 + id).ToString("D11"), ZoneId = input.ZoneId,
                    CustomerNumber = id, s0 = 1, UsageId = id, MeterDiameterId = 15, DomesticUnit = 1,
                    BrokerId = 1
                });
            }
            if (type == typeof(IT51QueryService))
                return Task.FromResult(SewageStateEnum.None);
            if (type == typeof(IMotherQueryService))
            {
                Assert.Equal(input.ZoneId, args[1]);
                return Task.FromResult<MotherShareDto?>(null);
            }
            if (type == typeof(ISaleGetHandler))
            {
                SaleInputDto sale = Assert.IsType<SaleInputDto>(args[0]);
                Assert.Equal(input.ZoneId, sale.ZoneId);
                Assert.True(sale.HasWaterBroker);
                calls.Add($"price-{sale.UsageId}");
                SaleDataOutputDto[] items = sale.UsageId == 1
                    ? [new(101, "water", 120, 0, 120), new(201, "sewage", 30, 0, 30), new(701, "broker", 400, 0, 400)]
                    : [new(101, "water", 110, 0, 100), new(701, "broker", 400, 0, 400)];
                return Task.FromResult(new ReportOutput<SaleHeaderOutputDto, SaleDataOutputDto>("sale", new SaleHeaderOutputDto(), items));
            }
            throw new InvalidOperationException($"Unexpected service call {method.Name}");
        });

        NewSaleComparisonOutputDto report = await service.CompareAsync(input, User(), CancellationToken.None);
        Assert.Equal(5, report.TotalCount);
        Assert.Equal(3, report.ComparedCount);
        Assert.Equal(2, report.MismatchCount);
        Assert.Equal(2, report.FailedCount);
        NewSaleComparisonRowDto offset = report.Rows[0];
        Assert.Equal(150L, offset.PreviousAmount);
        Assert.Equal(150L, offset.CurrentAmount);
        Assert.Equal(0L, offset.Difference);
        Assert.True(offset.HasMismatch);
        Assert.False(offset.HasTotalMismatch);
        Assert.DoesNotContain(offset.Items, item => item.ItemId == 701);
        Assert.Equal(20L, offset.Items.Single(item => item.ItemId == 101).Difference);
        Assert.Equal(-20L, offset.Items.Single(item => item.ItemId == 201).Difference);
        Assert.False(report.Rows[1].HasMismatch);
        Assert.Null(report.Rows[2].CurrentAmount);
        Assert.Null(report.Rows[2].HasMismatch);
        Assert.Null(report.Rows[3].PreviousAmount);
        Assert.NotEmpty(report.Rows[3].Error!);
        Assert.Equal(10L, report.Rows[4].Difference);
        Assert.True(report.Rows[4].HasTotalMismatch);
        Assert.True(report.Rows[4].HasMismatch);
        Assert.Equal("Current", report.TariffMode);
        Assert.Equal(new[] { "access", "archive", "request-1", "price-1", "request-2", "price-2", "request-5", "price-5" }, calls);
    }

    [Theory]
    [InlineData(0, "1405/01/01", "1405/02/01")]
    [InlineData(131420, "1405/02/01", "1405/01/01")]
    [InlineData(131420, "1405/13/01", "1405/02/01")]
    public async Task InvalidInputIsRejectedBeforeDatabaseQueries(int zoneId, string from, string to)
    {
        INewSaleComparisonService service = CreateService((type, method, args) => throw new InvalidOperationException("Unexpected query"));
        await Assert.ThrowsAsync<CustomValidationException>(() => service.CompareAsync(
            new() { ZoneId = zoneId, FromDate = from, ToDate = to }, User(), CancellationToken.None));
    }

    [Fact]
    public async Task ComparisonUsesTheInheritedShareWithTheRealSaleCalculator()
    {
        NewSaleComparisonInputDto input = new() { ZoneId = 131420, FromDate = "1405/01/01", ToDate = "1405/02/01" };
        const string track = "00000000101";
        NewSaleArchivedItemDto[] oldItems =
        [
            Item(track, 101, 100003, 1),
            Item(track, 311, 1103, 1),
            Item(track, 100, 1025, 1)
        ];
        bool readMother = false;
        INewSaleComparisonService service = CreateService((type, method, args) =>
        {
            if (type == typeof(ICommonZoneService)) return Task.FromResult<IEnumerable<int>>([input.ZoneId]);
            if (type == typeof(INewSaleComparisonQueryService)) return Task.FromResult<IEnumerable<NewSaleArchivedItemDto>>(oldItems);
            if (type == typeof(IMoshtrakQueryService))
                return Task.FromResult(new MoshtrakOutputDto
                {
                    Id = 1, StringTrackNumber = track, ZoneId = input.ZoneId, CustomerNumber = 1,
                    s0 = 1, UsageId = 1, MeterDiameterId = 15, DomesticUnit = 2, BrokerId = 1
                });
            if (type == typeof(IT51QueryService)) return Task.FromResult(SewageStateEnum.None);
            if (type == typeof(IMotherQueryService))
            {
                Assert.Equal(track, args[0]);
                Assert.Equal(input.ZoneId, args[1]);
                readMother = true;
                return Task.FromResult<MotherShareDto?>(new() { DomesticUnit = 1 });
            }
            if (type == typeof(ISaleGetHandler))
                return SaleCalculationReadabilityTests.CreateHandler(SewageStateEnum.None, true)
                    .Handle((SaleInputDto)args[0]!, (CancellationToken)args[1]!);
            throw new InvalidOperationException($"Unexpected service call {method.Name}");
        });
        NewSaleComparisonOutputDto result = await service.CompareAsync(input, User(), CancellationToken.None);
        Assert.True(readMother);
        NewSaleComparisonRowDto row = Assert.Single(result.Rows);
        Assert.Null(row.Error);
        Assert.False(row.HasMismatch);
        Assert.Equal(0L, row.Difference);
        Assert.Equal(1, row.InheritedShare!.DomesticUnit);
        Assert.Equal(100003L, row.Items.Single(item => item.ItemId == 101).CurrentAmount);
    }

    private static NewSaleArchivedItemDto Item(string track, int itemId, long? amount, int id) => new()
    {
        TrackNumber = track, ItemId = itemId, PreviousAmount = amount, MoshtrakId = id,
        CustomerNumber = id, CustomerCount = 1, RequestCount = 1, FirstDate = "1405/01/01", LastDate = "1405/01/01"
    };

    private static IAppUser User()
    {
        AfterSaleQueryProxy proxy = (AfterSaleQueryProxy)DispatchProxy.Create(typeof(IAppUser), typeof(AfterSaleQueryProxy));
        proxy.Call = (method, args) => throw new InvalidOperationException($"Unexpected user property {method.Name}");
        return (IAppUser)proxy;
    }

    private static INewSaleComparisonService CreateService(Func<Type, MethodInfo, object?[], object> call)
    {
        Type type = typeof(INewSaleComparisonService).Assembly.GetType(
            "Aban360.CalculationPool.Application.Features.Sale.Services.NewSaleComparisonService", true)!;
        ConstructorInfo constructor = type.GetConstructors().Single();
        object[] dependencies = constructor.GetParameters().Select(parameter =>
        {
            if (parameter.ParameterType.IsGenericType &&
                parameter.ParameterType.GetGenericTypeDefinition() == typeof(Microsoft.Extensions.Logging.ILogger<>))
            {
                Type logger = typeof(NullLogger<>).MakeGenericType(type);
                return logger.GetField("Instance")?.GetValue(null) ?? logger.GetProperty("Instance")!.GetValue(null)!;
            }
            AfterSaleQueryProxy proxy = (AfterSaleQueryProxy)DispatchProxy.Create(parameter.ParameterType, typeof(AfterSaleQueryProxy));
            proxy.Call = (method, args) => call(parameter.ParameterType, method, args);
            return proxy;
        }).ToArray();
        return (INewSaleComparisonService)constructor.Invoke(dependencies);
    }
}
