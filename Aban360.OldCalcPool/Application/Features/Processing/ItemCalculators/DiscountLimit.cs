using Aban360.OldCalcPool.Domain.Features.Processing.Dto.Queries.Output;

namespace Aban360.OldCalcPool.Application.Features.Processing.ItemCalculators
{
    internal static class DiscountLimit
    {
        internal static TariffItemResult Create(double amount, double calculatedDiscount)
        {
            // Cap ordinary charges without changing the existing treatment of signed amounts.
            return new TariffItemResult(amount >= 0 ? Math.Min(amount, calculatedDiscount) : calculatedDiscount);
        }
    }
}
