using Microsoft.Extensions.DependencyInjection;
using Scrutor;
using System.Reflection;

namespace Aban360.CalculationPool.Infrastructure.Extensions
{
    public static class ConfigureServices
    {
        public static void AddCalculationPoolInfrastructureInjections(this IServiceCollection services)
        {
            services.Scan(scan =>
                          scan
                            .FromAssemblies(Assembly.GetExecutingAssembly())
                            .AddClasses(classes => classes.InNamespaces("Aban360.CalculationPool.Infrastructure"), publicOnly: false)
                            .UsingRegistrationStrategy(RegistrationStrategy.Throw)
                            .AsMatchingInterface()
                            .WithScopedLifetime());

        }
    }
}
