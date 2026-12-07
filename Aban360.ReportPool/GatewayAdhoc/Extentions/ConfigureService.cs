using Microsoft.Extensions.DependencyInjection;
using Scrutor;
using System.Reflection;

namespace Aban360.ReportPool.GatewayAdhoc.Extensions
{
    public static class ConfigureService
    {
        public static void AddReportPoolGatewayInjections(this IServiceCollection services)
        {
            services.Scan(scan =>
                          scan
                            .FromAssemblies(Assembly.GetExecutingAssembly())
                            .AddClasses(classes => classes.InNamespaces("Aban360.ReportPool.GatewayAdhoc"), publicOnly: false)
                            .UsingRegistrationStrategy(RegistrationStrategy.Throw)
                            .AsMatchingInterface()
                            .WithScopedLifetime());
        }
    }
}
