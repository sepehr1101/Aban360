using System.Reflection;
using Aban360.CalculationPool.Application.Features.MeterReading.Services;
using Aban360.CalculationPool.Application.Features.Sale.Handlers.Commands.Contracts;
using Aban360.CalculationPool.Application.Features.ServiceLink.Services;
using Aban360.ClaimPool.Application.Features.Request.Services;
using Aban360.Common.Db.DbSeeder.Contracts;
using Aban360.OldCalcPool.Application.Features.Processing.Services;
using Aban360.OldCalcPool.Application.Features.WaterReturn.Handlers.Commands.Contracts;
using Aban360.OldCalcPool.Application.Features.WaterReturn.Validations;
using Aban360.OldCalcPool.Persistence.DbSeeder.Implementations;
using Aban360.OldCalcPool.Domain.Features.WaterReturn.Dto.Queries;
using FluentValidation;
using Hangfire;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Xunit;
using ApiController = Aban360.Api.Controllers.V1.BaseController;
using BridgeController = Aban360.BrdigeApi.Controllers.V1.BaseController;

// Host registration scans loaded assemblies while other fixtures emit DispatchProxy types.
[CollectionDefinition("Billing host registration", DisableParallelization = true)]
public sealed class BillingHostRegistrationCollection
{
}

[Collection("Billing host registration")]
public sealed class BillingPoolRegistrationTests
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void BillingAndClaimServicesResolveOncePerScopeThroughHostRegistration(bool bridge)
    {
        Assembly host = bridge ? typeof(BridgeController).Assembly : typeof(ApiController).Assembly;
        Type registration = host.GetType($"{host.GetName().Name}.Extensions.ConfigureDependencies", throwOnError: true)!;
        Action<IServiceCollection> addDependencies = registration.GetMethod("AddDI")!.CreateDelegate<Action<IServiceCollection>>();
        const string isolatedConnection = "Server=tcp:127.0.0.1,1;Database=Aban360Test;Integrated Security=true;Connect Timeout=1";
        IConfiguration configuration = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["ConnectionStrings:DefaultConnection"] = isolatedConnection,
            ["ConnectionStrings:ReportConnection"] = isolatedConnection,
        }).Build();

        ServiceCollection services = new();
        services.AddSingleton(configuration);
        services.AddLogging();
        services.AddOptions();
        services.AddMemoryCache();
        services.AddHttpContextAccessor();
        services.AddHttpClient();
        services.AddSingleton((IBackgroundJobClient)BillingQueryStub.For(typeof(IBackgroundJobClient), method =>
            throw new InvalidOperationException($"Unexpected Hangfire call while resolving services: {method.Name}")));
        addDependencies(services);

        if (bridge)
            Aban360.BrdigeApi.Extensions.ConfigureDbContext.AddCustomDbContext(services, configuration);
        else
            Aban360.Api.Extensions.ConfigureDbContext.AddCustomDbContext(services, configuration);

        // The shared test process generates DispatchProxy validators for other fixtures.
        // Application hosts only load the concrete validators at this point.
        foreach (ServiceDescriptor descriptor in services.Where(descriptor =>
            descriptor.ImplementationType?.Assembly.IsDynamic == true && descriptor.ServiceType.IsGenericType &&
            descriptor.ServiceType.GetGenericTypeDefinition() == typeof(IValidator<>)).ToArray())
            services.Remove(descriptor);

        using ServiceProvider provider = services.BuildServiceProvider(new ServiceProviderOptions { ValidateScopes = true });
        using IServiceScope first = provider.CreateScope();
        using IServiceScope second = provider.CreateScope();
        Type[] contracts =
        [
            typeof(IBillGenerationService), typeof(IBillRemovalService),
            typeof(IReturnBillSetConfirmHandler), typeof(IReturnedBillRemoveHandler),
            typeof(IMeterFlowService), typeof(ITankerInsertHandler), typeof(IServiceLinkPaymentService),
            typeof(Aban360.SystemPool.Application.Features.Settings.Services.IBillIssuanceSettingsService),
            typeof(IRequestRegistrationService), typeof(ICalculationRequestWorkflowService),
            typeof(IManualCalculationRequestService),
        ];

        foreach (Type contract in contracts)
        {
            ServiceDescriptor service = Assert.Single(services, descriptor => descriptor.ServiceType == contract);
            Assert.Equal(ServiceLifetime.Scoped, service.Lifetime);
            object instance = Assert.Single(first.ServiceProvider.GetServices(contract))!;
            Assert.Equal(service.ImplementationType, instance.GetType());
            Assert.Same(instance, first.ServiceProvider.GetRequiredService(contract));
            Assert.NotSame(instance, second.ServiceProvider.GetRequiredService(contract));
        }

        Assert.IsType<ReturnBillManualValidator>(Assert.Single(first.ServiceProvider.GetServices<IValidator<ReturnBillManualInputDto>>()));
        Assert.IsType<ReturnBillConfirmValidator>(Assert.Single(first.ServiceProvider.GetServices<IValidator<ReturnBillConfirmeByBillIdInputDto>>()));

        foreach (Type seeder in new[] { typeof(BillReturnCauseSeeder), typeof(VirtualCategorySeeder) })
        {
            ServiceDescriptor seederRegistration = Assert.Single(services, descriptor =>
                descriptor.ServiceType == typeof(IDataSeeder) && descriptor.ImplementationType == seeder);
            Assert.Equal(ServiceLifetime.Scoped, seederRegistration.Lifetime);
        }
    }
}
