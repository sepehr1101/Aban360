namespace Aban360.OldCalcPool.Domain.Features.Processing.Dto.Commands;

public sealed record DiscountRepairRequest(string FromDate, string ToDate, int? ZoneId);
public sealed record DiscountRepairRun(Guid Id, Guid RequestedBy, string FromDate, string ToDate, int? ZoneId, string Status)
{
    public bool CanRestore =>
        Status is "Applying" or "Applied" or "ApplyIncomplete" or "Restoring" or "RestorePartial" or "RestoreIncomplete" or "Restored";
}
public sealed record DiscountRepairSummary(string DatabaseName, string Status, string? Reason, long Count);

public sealed record DiscountRepairAmounts(decimal AbBaha, decimal FasBaha, decimal AbonAb, decimal AbonFas,
    decimal Shahrdari, decimal ZaribFasl, decimal Bodjeh, decimal Javani, decimal Avarez)
{
    public decimal RegionalTotal => AbBaha + FasBaha + AbonAb + AbonFas + Shahrdari + ZaribFasl + Bodjeh;
    public decimal Total => RegionalTotal + Javani + Avarez;
}

public sealed record DiscountRepairItem(long Id, string DatabaseName, int ZoneId, int CustomerNumber, string BillId,
    string PaymentId, string RegisterDate, decimal OriginalTotal, decimal? CalculatedTotal, DiscountRepairAmounts? Amounts,
    string Status, string? Reason);
