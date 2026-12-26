using System.Security.Claims;
using System.Text.Json;
using Aban360.Api.Controllers.V1.ClaimPool.Request.Commands;
using Aban360.CalculationPool.Application.Features.Sale.Services;
using Aban360.CalculationPool.Domain.Features.Sale.Dto.Output;
using Aban360.ClaimPool.Application.Extentions;
using Aban360.ClaimPool.Application.Features.Request.Services;
using Aban360.ClaimPool.Domain.Features.Request.Dto.Commands;
using Aban360.ClaimPool.Domain.Features.Request.Dto.Queries;
using Aban360.ClaimPool.Persistence.Features.Request.Queries.Contracts;
using Aban360.Common.BaseEntities;
using Aban360.Common.Categories.ApiResponse;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

public sealed class CalculationRequestDisplayTests
{
    [Theory]
    [InlineData(1, "فروش جدید")]
    [InlineData(2, "پس از فروش")]
    public async Task CalculationConfirmationReturnsServiceGroupAlongsideExistingFields(int serviceGroupId, string serviceGroupTitle)
    {
        SetCalculationRequestInputDto input = new() { TrackNumber = 8123, Description = "confirm" };
        SetCalculationRequestOutputDto output = new(input.TrackNumber, input.Description, serviceGroupId, serviceGroupTitle);
        ICalculationRequestWorkflowService workflow = (ICalculationRequestWorkflowService)BillingQueryStub.For(
            typeof(ICalculationRequestWorkflowService), (method, arguments) =>
            {
                Assert.Equal(nameof(ICalculationRequestWorkflowService.CalculationRequestConfirmAsync), method.Name);
                Assert.Same(input, arguments[0]);
                Assert.Equal(666, arguments[1]);
                return Task.FromResult(output);
            });
        CalculationRequestController controller = new(
            (ICalculationRequestPricingService)BillingQueryStub.For(typeof(ICalculationRequestPricingService), UnexpectedCall),
            workflow,
            (IManualCalculationRequestService)BillingQueryStub.For(typeof(IManualCalculationRequestService), UnexpectedCall));
        controller.ControllerContext = new ControllerContext
        {
            HttpContext = new DefaultHttpContext
            {
                User = new ClaimsPrincipal(new ClaimsIdentity([new Claim(ClaimTypes.Name, "666")], "test")),
            },
        };

        OkObjectResult response = Assert.IsType<OkObjectResult>(await controller.CalculationConfirm(input, CancellationToken.None));
        ApiResponseEnvelope<SetCalculationRequestOutputDto> envelope = Assert.IsType<ApiResponseEnvelope<SetCalculationRequestOutputDto>>(response.Value);
        JsonElement data = JsonSerializer.SerializeToElement(envelope.Data, new JsonSerializerOptions(JsonSerializerDefaults.Web));
        Assert.Equal(input.TrackNumber, data.GetProperty("trackNumber").GetInt32());
        Assert.Equal(input.Description, data.GetProperty("description").GetString());
        Assert.Equal(serviceGroupId, data.GetProperty("serviceGroupId").GetInt32());
        Assert.Equal(serviceGroupTitle, data.GetProperty("serviceGroupTitle").GetString());
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task DisplayPreservesTrackingAndMapsNetAmountsToSaleReport(bool empty)
    {
        TrackingOutputDto tracking = new()
        {
            TrackId = Guid.NewGuid(),
            TrackNumber = 8123,
            StringTrackNumber = "00008123",
            ZoneId = 131420,
        };
        const long largeAmount = 3_000_000_000L;
        CalculationRequestDisplayDataOutputDto[] rows = empty ? [] :
        [
            new(14, "Installation", largeAmount, 100, largeAmount - 100, 8, "Discount", true),
            new(15, "Adjustment", -50, 0, 0, 0, null, false),
        ];
        List<string> calls = [];
        ServiceCollection services = new();
        services.AddClaimPoolApplicationInjections();
        services.AddSingleton<IConfiguration>(new ConfigurationBuilder().Build());
        services.AddSingleton((ITrackingQueryService)BillingQueryStub.For(typeof(ITrackingQueryService), (method, arguments) =>
        {
            Assert.Equal(nameof(ITrackingQueryService.GetLatest), method.Name);
            Assert.Collection(arguments, number => Assert.Equal(tracking.TrackNumber, Assert.IsType<int>(number)),
                required => Assert.True(Assert.IsType<bool>(required)));
            calls.Add("tracking");
            return Task.FromResult(tracking);
        }));
        services.AddSingleton((IKartQueryService)BillingQueryStub.For(typeof(IKartQueryService), (method, arguments) =>
        {
            Assert.Equal(nameof(IKartQueryService.Get), method.Name);
            Assert.Collection(arguments, number => Assert.Equal(tracking.StringTrackNumber, Assert.IsType<string>(number)),
                zone => Assert.Equal(tracking.ZoneId, Assert.IsType<int>(zone)));
            calls.Add("kart");
            return Task.FromResult<IEnumerable<CalculationRequestDisplayDataOutputDto>>(rows);
        }));
        services.AddSingleton((IMoshtrakQueryService)BillingQueryStub.For(typeof(IMoshtrakQueryService), UnexpectedCall));
        services.AddSingleton((IGhestQueryService)BillingQueryStub.For(typeof(IGhestQueryService), UnexpectedCall));
        using ServiceProvider provider = services.BuildServiceProvider(new ServiceProviderOptions { ValidateScopes = true });
        using IServiceScope scope = provider.CreateScope();
        ICalculationRequestWorkflowService service = scope.ServiceProvider.GetRequiredService<ICalculationRequestWorkflowService>();

        ReportOutput<SaleAndAfterSaleHeaderOutputDto, SaleAndAfterSaleDataOutputDto> result =
            await service.CalculationRequestDisplayAsync(tracking.TrackNumber, CancellationToken.None);

        Assert.Equal(new[] { "tracking", "kart" }, calls);
        if (empty)
        {
            Assert.Equal(new SaleAndAfterSaleHeaderOutputDto(0, 0, 0, 0, tracking.TrackId), result.ReportHeader);
            Assert.Empty(result.ReportData);
            return;
        }

        Assert.Equal(new SaleAndAfterSaleHeaderOutputDto(largeAmount - 50, 100, largeAmount - 100, 2, tracking.TrackId),
            result.ReportHeader);
        SaleAndAfterSaleDataOutputDto[] expected =
        [
            new(14, "Installation", largeAmount, 100, largeAmount - 100, 8, "Discount", true),
            new(15, "Adjustment", -50, 0, 0, 0, string.Empty, false),
        ];
        Assert.Equal(expected, result.ReportData.ToArray());
    }

    private static object UnexpectedCall(System.Reflection.MethodInfo method) =>
        throw new InvalidOperationException($"Unexpected request dependency call: {method.Name}");
}
