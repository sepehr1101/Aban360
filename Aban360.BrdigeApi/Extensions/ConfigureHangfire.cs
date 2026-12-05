using Hangfire;

namespace Aban360.BrdigeApi.Extensions
{
    public static class ConfigureHangfire
    {
        internal static void AddHangfire(this WebApplicationBuilder builder)
        {
            builder.Services.AddHangfire(x =>
            {
                x.UseSimpleAssemblyNameTypeSerializer()
                .UseTypeResolver(typeName => Hangfire.Common.TypeHelper.DefaultTypeResolver(
                    Aban360.CalculationPool.CalculationPoolAssemblyNames.MapLegacyTypeName(
                        Aban360.ReportPool.ReportPoolAssemblyNames.MapLegacyTypeName(
                        Aban360.UserPool.UserPoolAssemblyNames.MapLegacyTypeName(typeName)))))
                    .UseRecommendedSerializerSettings()
                    .UseSqlServerStorage(builder.Configuration.GetConnectionString("DefaultConnection"));
            });
        }
    }
}
