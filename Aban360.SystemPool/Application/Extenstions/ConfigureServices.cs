using FluentValidation;
using Microsoft.Extensions.DependencyInjection;
using Scrutor;
using System.Reflection;
using Aban360.SystemPool.Application.Features.Settings.Services;
using Aban360.SystemPool.Persistence.Features.Settings.Contracts;
using Aban360.SystemPool.Persistence.Features.Settings.Implementations;

namespace Aban360.SystemPool.Application.Extenstions
{
    public static class ConfigureServices
    {
        public static void AddBillIssuanceSettingsInjections(this IServiceCollection services)
        {
            services.AddScoped<IBillIssuanceSettingsStore, BillIssuanceSettingsStore>();
            services.AddScoped<IBillIssuanceSettingsService, BillIssuanceSettingsService>();
        }

        public static void AddSystemPoolApplicationInjections(this IServiceCollection services)
        {
            services.AddAutoMapper(Assembly.GetExecutingAssembly());
            services.AddValidatorsFromAssemblies(AppDomain.CurrentDomain.GetAssemblies());

            services.Scan(scan =>
                          scan
                            .FromAssemblies(Assembly.GetExecutingAssembly())
                            .AddClasses(classes => classes.InNamespaces("Aban360.SystemPool.Application"), publicOnly: false)
                            .UsingRegistrationStrategy(RegistrationStrategy.Throw)
                            .AsMatchingInterface()
                            .WithScopedLifetime());
        }
    }
}
