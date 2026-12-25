using Aban360.CalculationPool.Domain.Features.Sale.Dto.Input;
using Aban360.ClaimPool.Domain.Features.Request.Dto.Queries;
using Aban360.Common.Exceptions;

namespace Aban360.CalculationPool.Application.Features.Sale.Helpers;

internal static class SaleInheritedShareCalculator
{
    internal static SaleInputDto GetChargeableInput(SaleInputDto original)
    {
        MotherShareDto? share = original.InheritedShare;
        if (share is null || !share.HasShare)
            return original;

        // The mother table holds the transferred water counts and capacity.
        // Keep the separately assessed sewage values and the original request intact.
        return original with
        {
            DomesticUnit = SubtractShare(original.DomesticUnit, share.DomesticUnit, "تعداد واحد مسکونی"),
            CommertialUnit = SubtractShare(original.CommertialUnit, share.CommercialUnit, "تعداد واحد تجاری"),
            OtherUnit = SubtractShare(original.OtherUnit, share.OtherUnit, "تعداد واحد سایر"),
            ContractualCapacity = SubtractShare(original.ContractualCapacity, share.ContractualCapacity, "ظرفیت قراردادی")
        };
    }

    private static int SubtractShare(int total, int inherited, string title)
    {
        if (inherited < 0 || inherited > total)
            throw new SaleException($"سهم رسیده از مادر برای {title} نامعتبر است؛ مقدار پرونده: {total}، سهم رسیده: {inherited}.");
        return total - inherited;
    }
}
