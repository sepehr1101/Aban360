namespace Aban360.ClaimPool.Domain.Features.Request.Dto.Queries
{
    public record CalculationRequestDisplayDataOutputDto
    {
        public int Id { get; set; }
        public string Title { get; set; }
        public long Amount { get; set; }
        public long Discount { get; set; }
        public long FinalAmount { get; set; }
        public int DiscountTypeId { get; set; }
        public string DiscountTypeTitle { get; set; }
        public bool Removable { get; set; }
        public CalculationRequestDisplayDataOutputDto(int id, string title, long amount, long discount, long finalAmount, int discountTypeId, string? discountTypeTitle, bool removable)
        {
            Id = id;
            Title = title;
            Amount = amount;
            Discount = discount;
            FinalAmount = finalAmount;
            DiscountTypeId = discountTypeId;
            Removable = removable;
            DiscountTypeTitle = discountTypeTitle ?? string.Empty;
        }
        public CalculationRequestDisplayDataOutputDto()
        {
        }
    }
}
