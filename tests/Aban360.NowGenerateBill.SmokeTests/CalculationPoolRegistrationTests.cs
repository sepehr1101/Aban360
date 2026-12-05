using System.Reflection;
using Aban360.OldCalcPool.Persistence.Features.Processing.Queries.Contracts;
using Aban360.CalculationPool.Application.Extensions;
using Aban360.CalculationPool.Infrastructure.Providers.CollectBills.Contracts;
using Aban360.CalculationPool.GatewayAdhoc.Extensions;
using Aban360.CalculationPool.GatewayAdhoc.Features.Sale.Queries.Contracts;
using Aban360.CalculationPool.Infrastructure.Extensions;
using Aban360.CalculationPool.Persistence.Extensions;
using Aban360.CalculationPool.Persistence.Features.MeterReading.Queries.Contracts;
using Aban360.NotificationPool.Application.Extensions;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

public sealed class CalculationPoolRegistrationTests
{
    [Fact]
    public void CalculationLayersShareOneAssemblyAndSeedScriptsKeepTheirPaths()
    {
        Assembly assembly = typeof(ISaleGetAddhoc).Assembly;
        Assert.Equal("Aban360.CalculationPool", assembly.GetName().Name);
        Assert.Same(assembly, typeof(ICollectBillsService).Assembly);
        Assert.Same(assembly, typeof(ICustomerInfoService).Assembly);

        string[] scripts = ["Services.sql", "SupportedField.sql", "Article11.sql",
            "InstallationAndEquipment.sql", "MeterFlowStep.sql", "supportedOperation.sql",
            "TankerWaterDistnaceTariff.sql"];
        foreach (string script in scripts)
        {
            string path = Path.Combine(AppContext.BaseDirectory, "DbSeeder", "DataScript", script);
            Assert.True(File.Exists(path), $"Missing calculation seed script: {path}");
        }
    }

    [Fact]
    public void StoredCollectBillsJobCanResolveItsOriginalType()
    {
        const string typeName =
            "Aban360.CalculationPool.Application.Features.CollectBills.Services.CollectBillsApplicationService";
        string storedName = typeName + ", Aban360.CalculationPool.Application";
        string currentName = Aban360.CalculationPool.CalculationPoolAssemblyNames.MapLegacyTypeName(storedName);
        Type resolved = Hangfire.Common.TypeHelper.DefaultTypeResolver(currentName);
        Assert.Equal(typeName, resolved.FullName);
        Assert.Same(typeof(ISaleGetAddhoc).Assembly, resolved.Assembly);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void RegistrationPreservesTheHostServiceBoundaries(bool includeGateway)
    {
        ServiceCollection services = new();
        services.AddCalculationPoolApplicationInjections();
        services.AddCalculationPoolPersistenceInjections();
        if (includeGateway)
        {
            services.AddCalculationPoolGatewayInjections();
        }
        services.AddCalculationPoolInfrastructureInjections();
        services.AddNotificationPoolApplicationInjections();

        Assert.Equal(includeGateway ? 1 : 0,
            services.Count(descriptor => descriptor.ServiceType == typeof(ISaleGetAddhoc)));
        ServiceDescriptor balance = Assert.Single(services,
            descriptor => descriptor.ServiceType == typeof(IBillGenerationBalanceQueryService));
        Assert.Equal(ServiceLifetime.Scoped, balance.Lifetime);
        Assert.Equal("CustomerInfoService", balance.ImplementationType?.Name);

        ServiceDescriptor smsTemplate = Assert.Single(services,
            descriptor => descriptor.ServiceType == typeof(ISmsStateTemplateQueryService));
        Assert.Equal(ServiceLifetime.Scoped, smsTemplate.Lifetime);
        Assert.Equal("SmsStateTemplateQueryService", smsTemplate.ImplementationType?.Name);
    }
}
