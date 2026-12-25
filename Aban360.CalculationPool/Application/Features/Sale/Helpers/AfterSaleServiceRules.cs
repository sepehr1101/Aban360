using Aban360.ClaimPool.Domain.Constants;

namespace Aban360.CalculationPool.Application.Features.Sale.Helpers;

internal static class AfterSaleServiceRules
{
    // Shared assessment changes affect water pricing only, unless a dedicated sewage service is also selected.
    private static bool IsWaterAssessmentService(CompanyServiceEnum service) => service is
        CompanyServiceEnum.IsTaqirVahed or CompanyServiceEnum.IsTaqirKarbari or
        CompanyServiceEnum.IsZarfiatQarardadi or CompanyServiceEnum.TajmiEdqam or
        CompanyServiceEnum.BarchidanEnsheab or CompanyServiceEnum.TaqirTarefe;

    internal static bool RequiresWaterPricing(IEnumerable<int> services) => services.Any(id =>
        IsWaterAssessmentService((CompanyServiceEnum)id) || (CompanyServiceEnum)id is
        CompanyServiceEnum.IsEnsheabAb or CompanyServiceEnum.IsTaqirQotrEnsheab or
        CompanyServiceEnum.KhanevarShomari or CompanyServiceEnum.AfterSaleIsAmadeSaziAb);

    internal static bool RequiresSewagePricing(IEnumerable<int> services) => services.Any(id =>
        (CompanyServiceEnum)id is
        CompanyServiceEnum.IsAfterSaleEnsheabFazelab or CompanyServiceEnum.TaqirQotrSifoon or
        CompanyServiceEnum.SifoonEzafe or CompanyServiceEnum.TavizSifoon or
        CompanyServiceEnum.JabejaiiSifoon or CompanyServiceEnum.AfterSaleIsAmadeSaziFazelab);
}
