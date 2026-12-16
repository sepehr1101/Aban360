using Aban360.Common.BaseEntities;

namespace Aban360.ReportPool.Domain.Features.Transactions
{
    public record BranchEventSummaryHeaderOutputDto: ReportHeaderBase
    {       
        public string FullName { get; set; }
        public string FirstName { get; set; }
        public string Surname { get; set; }
        public string ZoneTitle { get; set; }
        public string ZoneId { get; set; }
        public string RegionTitle { get; set; }
        public int RegionId{ get; set; }
        public string BillId { get; set; }
        public string ReadingNumber { get; set; }

        public string UsageTitle { get; set; }
        public string JobTitle { get; set; }
        public string GuildTitle { get; set; }

        public int DomesticUnit { get; set; }
        public int CommercialUnit { get; set; }
        public int OtherUnit { get; set; }
        public string MeterDiameterTitle { get; set; }
        public string SiphonDiameterTitle { get; set; }
        public string BranchTypeTitle { get; set; }
        public string DeletionStateTitle { get; set; }

        public long Remained { get; set; }
    }
}
