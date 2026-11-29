using Aban360.ClaimPool.Domain.Features.Metering.Entities;

namespace Aban360.ReportPool.Domain.Features.BuiltIns.ServiceLinkTransaction.Outputs
{
    public record MeterLifeDataOutputDto
    {
        public int ZoneId { get; set; }
        public string ZoneTitle { get; set; }
        public int CustomerNumber { get; set; }
        public string BillId { get; set; }
        public int BranchTypeId { get; set; }
        public int UsageId { get; set; }
        public string UsageTitle { get; set; }
        public int LifeInDay { get; set; }
        public string LifeText { get; set; }
        public int WaterDiameterId { get; set; }
        public string WaterDiameterTitle { get; set; }
        public int? DomesticCount { get; set; }
        public int? CommercialCount { get; set; }
        public int? OtherCount { get; set; }
        public int? ContractualCapacity { get; set; }
    }
}
