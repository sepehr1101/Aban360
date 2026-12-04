namespace Aban360.ReportPool.Domain.Features.BuiltIns.ServiceLinkTransaction.Outputs
{
    public record SewageWaterInstallationSummaryByUsageGroupDataOutputDto : SewageWaterInstallationSummaryDataOutputDto
    {
        public long ContractualCapacity { get; set; }
    }
}
