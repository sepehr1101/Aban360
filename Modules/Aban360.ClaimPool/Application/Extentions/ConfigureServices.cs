using FluentValidation;
using Microsoft.Extensions.DependencyInjection;
using Scrutor;
using System.Reflection;
using Aban360.ClaimPool.Application.Features.Request.Services;

namespace Aban360.ClaimPool.Application.Extentions
{
    public static class ConfigureServices
    {
        public static void AddClaimPoolApplicationInjections(this IServiceCollection services)
        {
            services.AddAutoMapper(Assembly.GetExecutingAssembly());
            services.AddValidatorsFromAssemblies(AppDomain.CurrentDomain.GetAssemblies().Where(assembly => !assembly.IsDynamic));

            services.Scan(scan =>
                          scan
                            .FromAssemblies(Assembly.GetExecutingAssembly())
                            .AddClasses(classes => classes.InNamespaces("Aban360.ClaimPool.Application"), publicOnly: false)
                            .UsingRegistrationStrategy(RegistrationStrategy.Throw)
                            .AsMatchingInterface()
                            .WithScopedLifetime());
            services.AddScoped<ILegacy1522RegistrationService>(provider =>
                (ILegacy1522RegistrationService)provider.GetRequiredService<IRequestRegistrationService>());
        }
    }
}
