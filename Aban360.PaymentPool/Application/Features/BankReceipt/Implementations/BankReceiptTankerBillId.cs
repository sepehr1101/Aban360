using System.Globalization;
using Aban360.Common.Extensions;
using Aban360.PaymentPool.Domain.Features.BankReceipt.Entities;

namespace Aban360.PaymentPool.Application.Features.BankReceipt.Implementations;

internal static class BankReceiptTankerBillId
{
    // TankerInsertHandler generates 9 + last four digits of ZoneId + barg_motam (000..999)
    // + three-digit city code + water service code (1) + check digit.
    internal static bool TryGetRoute(string billId, out (int ZoneSuffix, int CityCode) route)
    {
        route = default;
        if (billId.Length != 13 || billId[0] != '9' || billId[^2] != '1' ||
            !TransactionIdGenerator.IsBillIdStructureValid(billId))
            return false;

        int zoneSuffix = int.Parse(billId.AsSpan(1, 4), CultureInfo.InvariantCulture);
        int cityCode = int.Parse(billId.AsSpan(8, 3), CultureInfo.InvariantCulture);
        if (cityCode == 0) return false;

        route = (zoneSuffix, cityCode);
        return true;
    }

    internal static bool IsValid(BankReceiptRow row, IReadOnlySet<(int ZoneSuffix, int CityCode)> routes) =>
        row.TransactionTypeCode == 1 && TryGetRoute(row.BillId, out (int ZoneSuffix, int CityCode) route) && routes.Contains(route);
}
