namespace Aban360.PaymentPool.Domain.Features.BankReceipt.Dto
{
    public sealed record BankReceiptDistributionIssue(int LineNumber, string Code, string Message);

    public sealed record BankReceiptDistributionZone(
        int ZoneId, int WaterCount, long WaterAmount, int ServiceLinkCount, long ServiceLinkAmount);

    public sealed record BankReceiptDistributionDto(
        Guid ImportId, int UploaderId, int TotalCount, bool RolledBack,
        IReadOnlyCollection<BankReceiptDistributionZone> Zones,
        IReadOnlyCollection<BankReceiptDistributionIssue> Issues)
    {
        public int DistributedCount => Zones.Sum(zone => zone.WaterCount + zone.ServiceLinkCount);
        public long DistributedAmount => Zones.Sum(zone => zone.WaterAmount + zone.ServiceLinkAmount);
    }
}
