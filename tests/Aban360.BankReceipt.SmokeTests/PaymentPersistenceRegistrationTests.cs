using Aban360.PaymentPool.Application.Features.BankReceipt.Contracts;
using Aban360.PaymentPool.Persistence.Contexts.Implementations;
using Aban360.PaymentPool.Persistence.Extensions;
using Aban360.PaymentPool.Persistence.Features.BankReceipt.Contracts;
using Aban360.PaymentPool.Persistence.Features.BankReceipt.Implementations;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

public sealed class PaymentPersistenceRegistrationTests
{
    [Fact]
    public void PaymentPersistenceBuildsWithStartupValidationWithoutRegisteringNestedDataTypes()
    {
        ServiceCollection services = new();
        services.AddSingleton<IConfiguration>(new ConfigurationBuilder().Build());
        services.AddDbContext<PaymentPoolContext>(options =>
            options.UseSqlServer("Server=localhost;Database=PaymentPoolRegistrationTest;Integrated Security=true;TrustServerCertificate=true"));
        services.AddPaymentPoolPersistenceInjections();

        using ServiceProvider provider = services.BuildServiceProvider(new ServiceProviderOptions
        {
            ValidateOnBuild = true,
            ValidateScopes = true
        });

        Assert.DoesNotContain(services, descriptor => descriptor.ImplementationType?.IsNested == true);

        using IServiceScope first = provider.CreateScope();
        using IServiceScope second = provider.CreateScope();
        IBankReceiptReconciliationService reconciliation =
            Assert.IsType<BankReceiptReconciliationService>(
                Assert.Single(first.ServiceProvider.GetServices<IBankReceiptReconciliationService>()));
        Assert.Same(reconciliation, first.ServiceProvider.GetRequiredService<IBankReceiptReconciliationService>());
        Assert.NotSame(reconciliation, second.ServiceProvider.GetRequiredService<IBankReceiptReconciliationService>());
        Assert.IsType<BankReceiptDistributionService>(
            Assert.Single(first.ServiceProvider.GetServices<IBankReceiptDistributionService>()));
    }
}
