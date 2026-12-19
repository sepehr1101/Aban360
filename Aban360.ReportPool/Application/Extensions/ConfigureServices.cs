using FluentValidation;
using Aban360.Common.Caching;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Scrutor;
using System.Reflection;

namespace Aban360.ReportPool.Application.Extensions
{
    public static class ConfigureServices
    {
        public static void AddReportPoolApplicationInjections(this IServiceCollection services)
        {
            services.TryAddSingleton<IQueryCache, MemoryQueryCache>();
            services.AddOptions<ReportCacheOptions>();
            services.TryAddSingleton<ReportCachePolicy>();
            services.TryAddSingleton<ReportQueryCache>();
            services.AddAutoMapper(Assembly.GetExecutingAssembly());
            services.AddValidatorsFromAssemblies(AppDomain.CurrentDomain.GetAssemblies());

            services.Scan(scan =>
                          scan
                            .FromAssemblies(Assembly.GetExecutingAssembly())
                            .AddClasses(classes => classes.InNamespaces("Aban360.ReportPool.Application"), publicOnly: false)
                            .UsingRegistrationStrategy(RegistrationStrategy.Throw)
                            .AsMatchingInterface()
                            .WithScopedLifetime());
        }
    }
}
