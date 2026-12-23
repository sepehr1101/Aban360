using System.Reflection;
using Aban360.CalculationPool.Domain.Features.Sale.Dto.Output;
using Aban360.ClaimPool.Application.Features.Request.Services;
using Aban360.ClaimPool.Domain.Constants;
using Aban360.ClaimPool.Domain.Features.Request.Dto.Commands;
using Aban360.ClaimPool.Domain.Features.Request.Dto.Queries;
using Aban360.ClaimPool.Persistence.Features.Request.Queries.Contracts;
using Aban360.Common.BaseEntities;
using Aban360.Common.Exceptions;
using Aban360.Common.Literals;
using Microsoft.Extensions.Configuration;
using Xunit;

public sealed class CalculationRequestWorkflowReadabilityTests
{
    [Fact]
    public async Task ConfirmationPreservesStatusRulesAndValidationOrder()
    {
        foreach (TrackingStatusEnum status in Enum.GetValues<TrackingStatusEnum>())
        foreach (bool hasInstallment in new[] { false, true })
        foreach (bool hasCustomer in new[] { false, true })
        foreach (bool hasBillId in new[] { false, true })
        {
            Fixture fixture = new(status, hasInstallment, hasCustomer, hasBillId);
            Task confirm() => fixture.Service.CalculationRequestConfirmAsync(new() { TrackNumber = fixture.Tracking.TrackNumber, Description = "confirm" }, 666, CancellationToken.None);
            string? expectedError = !hasInstallment ? ExceptionLiterals.InvalidCalculationConfirmed :
                !hasCustomer || !hasBillId ? ExceptionLiterals.SetBillId :
                status is not (TrackingStatusEnum.CalculationConfirmed or TrackingStatusEnum.ReCalculation or TrackingStatusEnum.SetAssessmentResult) ? ExceptionLiterals.InvalidStatusId : null;
            if (expectedError is null)
            {
                // A valid request reaches the SQL boundary; no connection string is configured.
                await Assert.ThrowsAsync<ArgumentIsNullException>(confirm);
            }
            else
            {
                InvalidTrackingException error = await Assert.ThrowsAsync<InvalidTrackingException>(confirm);
                Assert.Equal(expectedError, error.Message);
            }
            Assert.Equal(new[] { "tracking", "valid-moshtrak", "ghest" }, fixture.Calls);
        }
    }

    [Fact]
    public async Task RecalculationPreservesRegisteredAndStatusRules()
    {
        foreach (TrackingStatusEnum status in Enum.GetValues<TrackingStatusEnum>())
        foreach (bool registered in new[] { false, true })
        {
            Fixture fixture = new(status, registered: registered);
            Task recalculate() => fixture.Service.ReCalculationRequestAsync(new() { TrackNumber = fixture.Tracking.TrackNumber, Description = "recalculate" }, 666, CancellationToken.None);
            if (registered || status is TrackingStatusEnum.ReCalculation or TrackingStatusEnum.Deleted)
            {
                InvalidTrackingException error = await Assert.ThrowsAsync<InvalidTrackingException>(recalculate);
                Assert.Equal(ExceptionLiterals.InvalidStatusId, error.Message);
            }
            else
            {
                await Assert.ThrowsAsync<ArgumentIsNullException>(recalculate);
            }
            Assert.Equal(new[] { "tracking", "moshtrak" }, fixture.Calls);
        }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task DisplayPreservesExistingMappingAndTrackingId(bool empty)
    {
        Fixture fixture = new(TrackingStatusEnum.CalculationConfirmed, empty: empty);
        ReportOutput<SaleAndAfterSaleHeaderOutputDto, SaleAndAfterSaleDataOutputDto> result =
            await fixture.Service.CalculationRequestDisplayAsync(fixture.Tracking.TrackNumber, CancellationToken.None);
        Assert.Equal(new[] { "tracking", "kart" }, fixture.Calls);
        Assert.Equal(empty ? new SaleAndAfterSaleHeaderOutputDto(0, 0, 0, 0, fixture.Tracking.TrackId) :
            new SaleAndAfterSaleHeaderOutputDto(2_999_999_950L, 100, 2_999_999_900L, 2, fixture.Tracking.TrackId), result.ReportHeader);
        Assert.Equal(empty ? [] : new SaleAndAfterSaleDataOutputDto[]
        {
            new(14, "installation", 3_000_000_000L, 100, 2_999_999_900L, 8, "discount", true),
            new(15, "adjustment", -50, 0, 0, 0, "", false)
        }, result.ReportData.ToArray());
    }

    private sealed class Fixture
    {
        public readonly TrackingOutputDto Tracking = new() { TrackId = Guid.NewGuid(), TrackNumber = 8123, StringTrackNumber = "00000008123", ZoneId = 131420 };
        public readonly List<string> Calls = new();
        public ICalculationRequestWorkflowService Service { get; }

        public Fixture(TrackingStatusEnum status, bool hasInstallment = true, bool hasCustomer = true, bool hasBillId = true, bool registered = false, bool empty = false)
        {
            Tracking.StatusId = (int)status;
            Tracking.BillId = hasBillId ? "5562853516313" : " ";
            Type serviceType = typeof(ICalculationRequestWorkflowService).Assembly.GetType("Aban360.ClaimPool.Application.Features.Request.Services.CalculationRequestWorkflowService")!;
            Service = (ICalculationRequestWorkflowService)Activator.CreateInstance(serviceType,
                Proxy<ITrackingQueryService>((method, args) =>
                {
                    Assert.Equal("GetLatest", method.Name);
                    Assert.Equal(Tracking.TrackNumber, args[0]);
                    Calls.Add("tracking");
                    return Task.FromResult(Tracking);
                }),
                Proxy<IMoshtrakQueryService>((method, args) =>
                {
                    Assert.Equal(MoshtrakSearchTypeEnum.ByTrackNumber, args[1]);
                    Calls.Add(method.Name == "GetValid" ? "valid-moshtrak" : "moshtrak");
                    return Task.FromResult<IEnumerable<MoshtrakOutputDto>>([new() { CustomerNumber = hasCustomer ? 123 : 0, IsRegistered = registered }]);
                }),
                Proxy<IGhestQueryService>((method, args) =>
                {
                    Assert.Equal(Tracking.StringTrackNumber, args[0]);
                    Assert.Equal(Tracking.ZoneId, args[1]);
                    Calls.Add("ghest");
                    return Task.FromResult<IEnumerable<InstallmentRequestDataOutputDto>>(hasInstallment ? [new(10, "1405/10/01", "payment", 0)] : []);
                }),
                new ConfigurationBuilder().Build(),
                Proxy<IKartQueryService>((method, args) =>
                {
                    Assert.Equal(Tracking.StringTrackNumber, args[0]);
                    Assert.Equal(Tracking.ZoneId, args[1]);
                    Calls.Add("kart");
                    return Task.FromResult<IEnumerable<CalculationRequestDisplayDataOutputDto>>(empty ? [] :
                        [new(14, "installation", 3_000_000_000L, 100, 2_999_999_900L, 8, "discount", true), new(15, "adjustment", -50, 0, 0, 0, null, false)]);
                }))!;
        }
    }

    private static T Proxy<T>(Func<MethodInfo, object?[], object> call) where T : class
    {
        T instance = DispatchProxy.Create<T, AfterSaleQueryProxy>();
        ((AfterSaleQueryProxy)(object)instance).Call = call;
        return instance;
    }
}
