using System.Reflection;
using Aban360.Common.Db.DbSeeder.Contracts;
using Aban360.UserPool.Application.Features.Auth.Services;
using Aban360.UserPool.Application.Features.Auth.Services.Contracts;
using Aban360.UserPool.Application.Features.SubscriberRequests;
using Aban360.UserPool.Application.Features.Ticketing.Services;
using Aban360.UserPool.Domain.Features.SubscriberRequests;
using Aban360.UserPool.Domain.Features.Ticketing.Entities;
using Aban360.UserPool.Persistence.Contexts.UnitOfWork;
using Aban360.UserPool.Persistence.Contexts.Implementation;
using Aban360.UserPool.Persistence.DbSeeder.Implementations;
using Aban360.UserPool.Persistence.Features.Auth.Queries.Contracts;
using Aban360.UserPool.Persistence.Features.Ticketing.Commands.Contracts;
using Aban360.UserPool.Persistence.Features.Ticketing.Queries.Contracts;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using SmsHub.Persistence.DbSeeder.Implementations;
using Xunit;
using ApiController = Aban360.Api.Controllers.V1.BaseController;
using BridgeController = Aban360.BrdigeApi.Controllers.V1.BaseController;

namespace Aban360.UserPool.Tests;

public sealed class HostRegistrationTests
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task UserPoolServicesAreRegisteredOnceAndUseTheHostScope(bool bridge)
    {
        IConfiguration configuration = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["ConnectionStrings:DefaultConnection"] = HostRegistration.IsolatedConnection,
            ["ConnectionStrings:ReportConnection"] = HostRegistration.IsolatedConnection,
            ["SubscriberRequests:OtpHashKey"] = "user-pool-test-fixture-key-32-bytes",
        }).Build();
        ServiceCollection services = new();
        services.AddSingleton(configuration);
        services.AddLogging();
        services.AddMemoryCache();
        services.AddHttpContextAccessor();
        services.AddHttpClient();
        HostRegistration.AddDependencies(services, configuration, bridge);

        using ServiceProvider provider = services.BuildServiceProvider(new ServiceProviderOptions { ValidateScopes = true });
        using IServiceScope first = provider.CreateScope();
        using IServiceScope second = provider.CreateScope();

        Type[] contracts =
        [
            typeof(IUserAuthenticationService), typeof(IUserTokenService), typeof(ITokenValidatorService),
            typeof(IUserRoleMembershipService), typeof(IUserQueryService), typeof(IUserClaimQueryService),
            typeof(ITicketQueryService), typeof(ITicketMessageService), typeof(ITicketAttachmentService),
            typeof(ISubscriberRequestStore), typeof(IUnitOfWork), typeof(UserPoolContext), typeof(ITicketCommandService),
        ];
        foreach (Type contract in contracts)
        {
            AssertScoped(contract);
        }

        if (!bridge)
            AssertScoped(typeof(ISubscriberRequestService));

        Assert.DoesNotContain(services, descriptor => descriptor.ServiceType == typeof(ISubscriberRequestTransaction));
        Type[] seeders = [typeof(AccessTreeSeeder), typeof(CaptchaDataSeeder),
            typeof(CaptchaDisplayModeDataSeeder), typeof(CaptchaLanguageDataSeeder)];
        foreach (Type seeder in seeders)
            Assert.Single(services, descriptor => descriptor.ServiceType == typeof(IDataSeeder) && descriptor.ImplementationType == seeder);

        IUnitOfWork unitOfWork = first.ServiceProvider.GetRequiredService<IUnitOfWork>();
        ITicketCommandService tickets = first.ServiceProvider.GetRequiredService<ITicketCommandService>();
        Ticket ticket = new() { Subject = "Registration fixture", TicketNumber = "TEST-1" };
        await tickets.Add(ticket);
        Assert.Equal(EntityState.Added, unitOfWork.GetEntry(ticket).State);
        Assert.Equal(EntityState.Detached, second.ServiceProvider.GetRequiredService<IUnitOfWork>().GetEntry(ticket).State);

        void AssertScoped(Type contract)
        {
            ServiceDescriptor registration = Assert.Single(services, descriptor => descriptor.ServiceType == contract);
            Assert.Equal(ServiceLifetime.Scoped, registration.Lifetime);
            object service = first.ServiceProvider.GetRequiredService(contract);
            Assert.Same(service, first.ServiceProvider.GetRequiredService(contract));
            Assert.NotSame(service, second.ServiceProvider.GetRequiredService(contract));
        }
    }
}

internal static class HostRegistration
{
    internal const string IsolatedConnection = "Server=tcp:127.0.0.1,1;Database=Aban360Test;Integrated Security=true;Connect Timeout=1";

    internal static void AddDependencies(IServiceCollection services, IConfiguration configuration, bool bridge)
    {
        Assembly host = bridge ? typeof(BridgeController).Assembly : typeof(ApiController).Assembly;
        Type registration = host.GetType($"{host.GetName().Name}.Extensions.ConfigureDependencies", throwOnError: true)!;
        registration.GetMethod("AddDI")!.CreateDelegate<Action<IServiceCollection>>()(services);
        if (bridge)
        {
            Aban360.BrdigeApi.Extensions.ConfigureDbContext.AddCustomDbContext(services, configuration);
        }
        else
        {
            Aban360.Api.Extensions.ConfigureDbContext.AddCustomDbContext(services, configuration);
            Aban360.Api.Extensions.ConfigureSubscriberRequests.AddSubscriberRequests(services, configuration);
        }
    }
}
