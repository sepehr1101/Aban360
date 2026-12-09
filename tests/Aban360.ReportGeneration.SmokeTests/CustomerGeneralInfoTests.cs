using System.Reflection;
using Aban360.Api.Controllers.V1.ReportPool.ConsumersInfo;
using Aban360.Api.Cronjobs;
using Aban360.Common.BaseEntities;
using Aban360.Common.Categories.ApiResponse;
using Aban360.ReportPool.Application.Features.ConsumersInfo.Queries.Contracts;
using Aban360.ReportPool.Domain.Features.ConsumersInfo.Dto;
using Aban360.ReportPool.Persistence.Extentions;
using Aban360.ReportPool.Persistence.Features.ConsumersInfo.Contracts;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

public sealed class CustomerGeneralInfoTests
{
    [Fact]
    public async Task InfoPostsToTheExistingRouteAndReturnsTheHandlerReport()
    {
        CustomerGeneralInput input = new() { Input = "1234567890123", HasLocation = true };
        using CancellationTokenSource cancellation = new();
        CustomerGeneralInfoHandlerStub handler = new();
        IReportGenerator reportGenerator = DispatchProxy.Create<IReportGenerator, UnusedReportGenerator>();
        CustomerGeneralInfoController controller = new(handler, reportGenerator);
        MethodInfo action = typeof(CustomerGeneralInfoController).GetMethod(nameof(controller.info))!;

        Assert.Equal("v1/customer-general", typeof(CustomerGeneralInfoController).GetCustomAttribute<RouteAttribute>()!.Template);
        Assert.Equal("info", action.GetCustomAttribute<RouteAttribute>()!.Template);
        Assert.NotNull(action.GetCustomAttribute<HttpPostAttribute>());

        OkObjectResult result = Assert.IsType<OkObjectResult>(await controller.info(input, cancellation.Token));
        Assert.Same(input, handler.Input);
        Assert.Equal(cancellation.Token, handler.CancellationToken);
        ApiResponseEnvelope<ReportOutput<CustomerGeneralInfoHeaderDto, CustomerGeneralInfoDataDto>> envelope =
            Assert.IsType<ApiResponseEnvelope<ReportOutput<CustomerGeneralInfoHeaderDto, CustomerGeneralInfoDataDto>>>(result.Value);
        Assert.True(envelope.Success);
        Assert.Same(handler.Report, envelope.Data);
    }

    [Fact]
    public void PersonalQueryReadsCurrentWarehouseClientsAndPreservesReportAliases()
    {
        ServiceCollection services = new();
        services.AddSingleton<IConfiguration>(new ConfigurationBuilder().Build());
        services.AddReportPoolPersistenceInjections();
        using ServiceProvider provider = services.BuildServiceProvider();
        using IServiceScope scope = provider.CreateScope();
        ICustomerGeneralInfoQueryService service = scope.ServiceProvider.GetRequiredService<ICustomerGeneralInfoQueryService>();
        MethodInfo getPersonalQuery = service.GetType().GetMethod("GetPersonalQuery", BindingFlags.Instance | BindingFlags.NonPublic)!;
        string sql = Assert.IsType<string>(getPersonalQuery.Invoke(service, null));

        Assert.Contains("FROM [CustomerWarehouse].dbo.Clients c", sql);
        Assert.Contains("c.ZoneId = @zoneId", sql);
        Assert.Contains("c.CustomerNumber = @customerNumber", sql);
        Assert.Contains("c.ToDayJalali IS NULL", sql);
        Assert.Contains("TRIM(c.SureName) AS Surname", sql);
        Assert.Contains("c.DomesticCount AS DomesticUnit", sql);
        Assert.Contains("t46.C2 AS RegionTitle", sql);
        Assert.Contains("LEFT JOIN [Db70].dbo.T51 t51 ON c.ZoneId = t51.C0", sql);
        Assert.Contains("LEFT JOIN [Db70].dbo.t46 t46 ON t51.C1 = t46.C0", sql);
        Assert.Contains("LEFT JOIN CustomerWarehouse.dbo.WaterDebt wb ON c.BillId", sql);
        Assert.Contains("CAST(IIF(wb.id IS NULL, 0, wb.Debt) AS bigint) AS WaterDebtAmount", sql);
    }

    [Fact]
    public void QueryServiceMapsCustomerDetailsIntoTheExistingHeaderAndDataDtos()
    {
        ServiceCollection services = new();
        services.AddSingleton<IConfiguration>(new ConfigurationBuilder().Build());
        services.AddReportPoolPersistenceInjections();
        using ServiceProvider provider = services.BuildServiceProvider();
        using IServiceScope scope = provider.CreateScope();
        ICustomerGeneralInfoQueryService service = scope.ServiceProvider.GetRequiredService<ICustomerGeneralInfoQueryService>();
        CustomerGeneralInfoDto customer = new()
        {
            FirstName = "Ali",
            Surname = "Ahmadi",
            FullName = "Ali Ahmadi",
            ContractualCapacity = 25,
            DomesticUnit = 5,
            CommercialUnit = 2,
            OtherUnit = 1,
            TotalUnit = 8,
            LatestMeterNumber = 420,
            LatestMeterReading = "1405/08/05",
            LatestPaymentDateJalali = "1405/08/06",
            WaterDebtAmount = 120000
        };

        const BindingFlags mappingMethods = BindingFlags.Instance | BindingFlags.NonPublic;
        MethodInfo getHeader = service.GetType().GetMethod("GetHeader", mappingMethods)!;
        MethodInfo getData = service.GetType().GetMethod("GetData", mappingMethods)!;
        CustomerGeneralInfoHeaderDto header = Assert.IsType<CustomerGeneralInfoHeaderDto>(getHeader.Invoke(service, [customer]));
        CustomerGeneralInfoDataDto data = Assert.IsType<CustomerGeneralInfoDataDto>(getData.Invoke(service, [customer]));

        Assert.Equal(customer.FirstName, header.FirstName);
        Assert.Equal(customer.Surname, header.Surname);
        Assert.Equal(customer.FullName, header.FullName);
        Assert.Equal(customer.ContractualCapacity, header.ContractualCapacity);
        Assert.Equal(customer.DomesticUnit, data.DomesticUnit);
        Assert.Equal(customer.CommercialUnit, data.CommercialUnit);
        Assert.Equal(customer.OtherUnit, data.OtherUnit);
        Assert.Equal(customer.TotalUnit, data.TotalUnit);
        Assert.Equal(customer.LatestMeterNumber, data.LatestMeterNumber);
        Assert.Equal(customer.LatestMeterReading, data.LatestMeterReading);
        Assert.Equal(customer.LatestPaymentDateJalali, data.LatestPaymentDateJalali);
        Assert.Equal(customer.WaterDebtAmount, data.WaterDebtAmount);
    }

    public class UnusedReportGenerator : DispatchProxy
    {
        protected override object? Invoke(MethodInfo? targetMethod, object?[]? args) =>
            throw new InvalidOperationException("The info action should return the report directly.");
    }

    private sealed class CustomerGeneralInfoHandlerStub : ICustomerGeneralInfoGetHandler
    {
        public CustomerGeneralInput? Input { get; private set; }
        public CancellationToken CancellationToken { get; private set; }
        public ReportOutput<CustomerGeneralInfoHeaderDto, CustomerGeneralInfoDataDto> Report { get; } =
            new("Customer general info", new CustomerGeneralInfoHeaderDto(), [new CustomerGeneralInfoDataDto()]);

        public Task<ReportOutput<CustomerGeneralInfoHeaderDto, CustomerGeneralInfoDataDto>> Handle(
            CustomerGeneralInput input, CancellationToken cancellationToken)
        {
            Input = input;
            CancellationToken = cancellationToken;
            return Task.FromResult(Report);
        }
    }
}
