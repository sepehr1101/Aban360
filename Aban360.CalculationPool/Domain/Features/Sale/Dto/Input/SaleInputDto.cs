using Aban360.ClaimPool.Domain.Features.Request.Dto.Queries;

namespace Aban360.CalculationPool.Domain.Features.Sale.Dto.Input
{
    public record SaleInputDto
    {
        public short WaterDiameterId { get; set; }
        public short? SiphonDiameterId { get; set; }

        public int ZoneId { get; set; }
        public int UsageId { get; set; }
        public string? Block { get; set; }
       // public bool IsDomestic { get; set; }
        public bool? HasWaterBroker { get; set; }
        public int ContractualCapacity { get; set; }
        public int DomesticUnit { get; set; }
        public int CommertialUnit { get; set; }
        public int OtherUnit { get; set; }
        public int SewageContractualCapacity { get; set; }
        public int SewageDomesticUnit { get; set; }
        public int SewageCommertialUnit { get; set; }
        public int SewageOtherUnit { get; set; }

        public int? DiscountTypeId { get; set; }
        public int? DiscountCount { get; set; }
        public bool IsWaterDiscount { get; set; }
        public bool IsSewageDiscount { get; set; }

        public bool HasWaterArticle11 { get; set; }
        public bool HasSewageArticle11 { get; set; }

        // Server-side share from the mother table; never supplied by a sale API client.
        internal MotherShareDto? InheritedShare { get; set; }
        // Only after-sale comparisons may restrict which connection is priced.
        internal bool PriceWater { get; set; } = true;
        internal bool PriceSewage { get; set; } = true;
    }
}
