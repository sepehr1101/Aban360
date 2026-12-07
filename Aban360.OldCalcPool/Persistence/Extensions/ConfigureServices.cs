using Microsoft.Extensions.DependencyInjection;
using Scrutor;
using Aban360.OldCalcPool.Persistence.Features.Processing.Queries.Implementations;
using System.Reflection;

namespace Aban360.OldCalcPool.Persistence.Extensions
{
    public static class ConfigureServices
    {
        public static void AddOldCalcPoolPersistenceInjections(this IServiceCollection services)
        {
            services.Scan(scan =>
                scan
                    .FromAssemblies(Assembly.GetExecutingAssembly())
                    .AddClasses(classes => classes.InNamespaces("Aban360.OldCalcPool.Persistence",
                        "Aban360.OldCalcPools.Persistence")
                        .Where(type => type.DeclaringType != typeof(DiscountRepairStore)), publicOnly: false)
                    .UsingRegistrationStrategy(RegistrationStrategy.Append)
                    .AsImplementedInterfaces()
                    .WithScopedLifetime());
            services.AddScoped<DiscountRepairStore>();
        }
    }
}
