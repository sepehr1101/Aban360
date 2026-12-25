using Aban360.NotificationPool.Application.Features.Sms;
using Aban360.BlobPool.Domain.Providers.Dto;
using Aban360.CalculationPool.Domain.Features.Bill.Entities;
using Aban360.Common.Authentication;
using Aban360.Common.Caching;
using Aban360.MeterPool.Domain.Features.AutoReading.Dtos.Queries;
using Aban360.ReportPool.Domain.Features.ConsumersInfo.Dto;
using Aban360.TaxPool.Domain.Features.MaaherSTP.Dto;
using Aban360.UserPool.Domain.Constants;
using Aban360.UserPool.Domain.Features.Auth.Dto.Queries;

namespace Aban360.Api.Extensions
{
    public static class ConfigureOptions
    {
        public static IServiceCollection AddCustomOptions(this IServiceCollection services, IConfiguration configuration)
        {
            services.AddBearerTokens(configuration);
            services.AddEsbAuthentication(configuration);
            services.AddApiSettings(configuration);
            services.AddOpenKm(configuration);
            services.Configure<SmsOptions>(configuration.GetSection(SmsOptions.SectionName));
            services.AddGeo(configuration);
            services.AddMaaher(configuration);
            services.AddMap(configuration);
            services.AddCollectBills(configuration);
            services.Configure<AutoReadingOptions>(configuration.GetSection(AutoReadingOptions.SectionName));
            services.Configure<ReportCacheOptions>(configuration.GetSection(ReportCacheOptions.SectionName));
            return services;
        }
        private static void AddEsbAuthentication(this IServiceCollection services, IConfiguration configuration)
        {
            EsbAuthenticationOptions options = configuration
                .GetRequiredSection(EsbAuthenticationOptions.SectionName)
                .Get<EsbAuthenticationOptions>()
                ?? throw new InvalidOperationException("ESB authentication configuration is missing.");

            if (!Uri.TryCreate(options.BaseUrl, UriKind.Absolute, out _) ||
                string.IsNullOrWhiteSpace(options.TokenEndpoint) ||
                string.IsNullOrWhiteSpace(options.Username) ||
                string.IsNullOrWhiteSpace(options.Password))
            {
                throw new InvalidOperationException("ESB authentication configuration is invalid.");
            }

            services.AddSingleton(options);
        }

        //TODO: remove Validate method and invoke it somewhere else
        private static void AddBearerTokens(this IServiceCollection services, IConfiguration configuration)
        {
            services.AddOptions<BearerTokenOptions>()
                .Bind(configuration.GetSection("BearerTokens"))
                .Validate(bearerTokens =>
                {
                    return bearerTokens.AccessTokenExpirationMinutes < bearerTokens.RefreshTokenExpirationMinutes;
                }, MessageResources.RefreshTokenIsLessThanToken);
        }
        private static void AddApiSettings(this IServiceCollection services, IConfiguration configuration)
        {
            services.AddOptions<ApiSettings>().Bind(configuration.GetSection("ApiSettings"));
        }
        private static void AddOpenKm(this IServiceCollection services, IConfiguration configuration)
        {
            services.Configure<OpenKmOptions>(configuration.GetSection(OpenKmOptions.SectionName));
        }
        private static void AddGeo(this IServiceCollection services, IConfiguration configuration)
        {
            services.Configure<GeoOptions>(configuration.GetSection(GeoOptions.SectionName));
        }
        private static void AddMaaher(this IServiceCollection services, IConfiguration configuration)
        {
            services.Configure<MaaherOptions>(configuration.GetSection(MaaherOptions.SectionName));
        }
        private static void AddMap(this IServiceCollection services, IConfiguration configuration)
        {
            services.Configure<MapOptions>(configuration.GetSection(MapOptions.SectionName));
        }
        private static void AddCollectBills(this IServiceCollection services, IConfiguration configuration)
        {
            services.Configure<CollectBillsOptions>(configuration.GetSection(CollectBillsOptions.SectionName));
        }
    }
}
