using Aban360.ClaimPool.Domain.Constants;
using Aban360.ClaimPool.Domain.Features.Request.Dto.Commands;

namespace Aban360.ClaimPool.Application.Features.Request.Services;

// IVR menu numbers are not Rayab company service IDs. Keep this translation at the boundary.
public static class Legacy1522Policy
{
    public const int Origin = 1522;
    public const int UserCode = 4096;

    public static int[]? SaleServices(int serviceId) => serviceId switch
    {
        1 => [(int)CompanyServiceEnum.IsEnsheabAb, (int)CompanyServiceEnum.SaleIsAmadeSaziAb],
        2 => [(int)CompanyServiceEnum.IsEnsheabAb, (int)CompanyServiceEnum.IsSaleEnsheabFazelab,
              (int)CompanyServiceEnum.SaleIsAmadeSaziAb, (int)CompanyServiceEnum.SaleIsAmadeSaziFazelab],
        3 => [(int)CompanyServiceEnum.LooleGozariAb],
        4 => [(int)CompanyServiceEnum.KontorMojaza],
        5 => [(int)CompanyServiceEnum.SaleNezamMohandesi],
        _ => null
    };

    public static int[]? AfterSaleServices(int serviceId) => serviceId switch
    {
        1 => [(int)CompanyServiceEnum.IsAfterSaleEnsheabFazelab, (int)CompanyServiceEnum.AfterSaleIsAmadeSaziFazelab],
        2 => [(int)CompanyServiceEnum.IsTaqirNam],
        3 => [(int)CompanyServiceEnum.IsTaqirKarbari],
        4 => [(int)CompanyServiceEnum.IsTaqirVahed],
        5 => [(int)CompanyServiceEnum.TaqirTarefe],
        6 => [(int)CompanyServiceEnum.Saier],
        _ => null
    };

    public static int? WaterService(int serviceId) => serviceId switch
    {
        1 => 63, 2 => 66, 3 => 60, 4 => 62,
        5 => 75, 6 => 76, 7 => 72, 8 => 78,
        _ => null
    };

    public static bool IsSaleDuplicate(bool registerDuplicate, int serviceId, string? previousNeighbour,
        string? neighbour, decimal? previousTrackNumber) =>
        !registerDuplicate && serviceId != 4 && previousTrackNumber.HasValue &&
        !string.IsNullOrWhiteSpace(previousNeighbour) &&
        string.Equals(previousNeighbour.Trim(), neighbour?.Trim(), StringComparison.Ordinal);

    // The existing IVR counts tracking rows, not distinct requests (including later workflow steps).
    public static bool IsWaterDuplicate(int trackingRowCount) => trackingRowCount > 2;

    public static string RegistrationLog(int key, Legacy1522Input input, int trackNumber)
    {
        string service = key switch
        {
            2 => "فروش انشعاب جدید",
            3 => "خدمات پس از فروش",
            4 => "خدمات آب بها",
            _ => throw new ArgumentOutOfRangeException(nameof(key))
        };
        string billLabel = key == 2 ? "شناسه قبض همسایه" : "شناسه قبض";
        string? billId = key == 2 ? input.NeighbourBillId : input.BillId;
        return $"ثبت درخواست {service} از سامانه 1522 (کلید {key}) | {billLabel}: {billId?.Trim()} | کد خدمت کلید: {input.ServiceId} | شماره پیگیری: {trackNumber}";
    }

    public static bool HasSewage(string? installationDate) =>
        !string.IsNullOrWhiteSpace(installationDate) && installationDate.Trim().Length >= 8 &&
        installationDate.Trim() != "00/00/00";

    public static void ApplyAfterSalePreparation(MoshtrakCreateDto request, bool hasSewage)
    {
        // The old system also selects preparation for change of usage or unit count.
        if (request.s2 == 1 || request.s16 == 1)
        {
            request.s26 = 1;
            if (hasSewage)
                request.s27 = 1;
        }
    }

    public static void ApplySalePreparation(MoshtrakCreateDto request, bool isPreparationDisabled)
    {
        if (!isPreparationDisabled)
            return;

        request.s26 = 0;
        request.s27 = 0;
        if (request.s0 == 1)
        {
            request.s11 = 1;
            request.s21 = 1;
            request.s23 = 1;
        }
        if (request.s1 == 1)
        {
            request.s12 = 1;
            request.s22 = 1;
        }
    }
}
