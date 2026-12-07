using Aban360.ReportPool.Application.Extensions;
using Aban360.ReportPool.GatewayAdhoc.Extensions;
using Aban360.ReportPool.Infrastructure.Extensions;
using Aban360.ReportPool.Persistence.Extentions;
using Microsoft.Extensions.DependencyInjection;

namespace Aban360.ReportPool.Extensions
{
    public static class ConfigureServices
    {
        public static void AddReportPoolInjections(this IServiceCollection services)
        {
            services.AddReportPoolApplicationInjections();
            services.AddReportPoolPersistenceInjections();
            services.AddReportPoolGatewayInjections();
            services.AddReportPoolInfrastructureInjections();
        }
    }
}
