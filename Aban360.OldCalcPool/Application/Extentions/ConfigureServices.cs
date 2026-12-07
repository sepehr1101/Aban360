using FluentValidation;
using Microsoft.Extensions.DependencyInjection;
using Scrutor;
using Aban360.OldCalcPool.Application.Features.Processing.Handlers.Commands.Implementations;
using System.Reflection;

namespace Aban360.OldCalcPool.Application.Extentions
{
    public static class ConfigureServices
    {
        public static void AddOldCalcPoolApplicationInjections(this IServiceCollection services)
        {
            //services.AddAutoMapper(Assembly.GetExecutingAssembly());
            services.AddValidatorsFromAssemblies(AppDomain.CurrentDomain.GetAssemblies());

            services.Scan(scan =>
                          scan
                            .FromAssemblies(Assembly.GetExecutingAssembly())
                            .AddClasses(classes => classes.InNamespaces("Aban360.OldCalcPool.Application",
                                "Aban360.CalculationPool.Application.Features.WaterReturn.Validations"), publicOnly: false)
                            .UsingRegistrationStrategy(RegistrationStrategy.Throw)
                            .AsMatchingInterface()
                            .WithScopedLifetime());
            services.AddScoped<OldTariffEngine>();
        }
    }
}
