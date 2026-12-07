using Aban360.Common.Db.Services;
using Microsoft.Extensions.DependencyInjection;

namespace Aban360.Common.Db.Extensions
{
    public static class ConfigureServices
    {
        public static void AddCommonDbInjections(this IServiceCollection services)
        {
            services.AddTransient<ICommonZoneService, CommonZoneService>();
            services.AddScoped<IVariabOperationValidationService, VariabService>();
            services.AddScoped<Aban360.OldCalcPool.Persistence.Features.Processing.Queries.Contracts.IVariabService, Aban360.OldCalcPool.Persistence.Features.Processing.Queries.Implementations.VariabNumberService>();
            services.AddTransient<ICommonMemberQueryService, CommonMemberQueryService>();
            services.AddTransient<IPreviousMeterReadingQueryService, PreviousMeterReadingQueryService>();
            services.AddTransient<IOpLogQueryService, OpLogQueryService>();
            services.AddTransient<IOpLogCommandService, OpLogCommandService>();
        }
    }
}
