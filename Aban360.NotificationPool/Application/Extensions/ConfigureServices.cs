using Aban360.CalculationPool.Persistence.Features.MeterReading.Queries.Contracts;
using Aban360.CalculationPool.Persistence.Features.MeterReading.Queries.Implementations;
using Microsoft.Extensions.DependencyInjection;
using Scrutor;
using System.Reflection;

namespace Aban360.NotificationPool.Application.Extensions
{
    public static class ConfigureServices
    {
        public static void AddNotificationPoolApplicationInjections(this IServiceCollection services)
        {           
            services.AddScoped<ISmsStateTemplateQueryService, SmsStateTemplateQueryService>();
            services.Scan(scan =>
                          scan
                            .FromAssemblies(Assembly.GetExecutingAssembly())
                            .AddClasses(classes => classes.InNamespaces("Aban360.NotificationPool.Application"), publicOnly: false)
                            .UsingRegistrationStrategy(RegistrationStrategy.Throw)
                            .AsMatchingInterface()
                            .WithScopedLifetime());
        }
    }
}
