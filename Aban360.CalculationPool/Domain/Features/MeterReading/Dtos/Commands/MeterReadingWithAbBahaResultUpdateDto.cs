namespace Aban360.CalculationPool.Domain.Features.MeterReading.Dtos.Commands
{
    public record MeterReadingWithAbBahaResultUpdateDto
    {
        public int Id { get; set; }
        public double SumItems { get; set; }
        public double SumItemsBeforeDiscount { get; set; }
        public double DiscountSum { get; set; }
        public double Consumption { get; set; }
        public double MonthlyConsumption { get; set; }
        public decimal AbBahaDiscount { get; init; }
        public decimal HotSeasonDiscount { get; init; }
        public decimal HotSeasonFazelabDiscount { get; init; }
        public decimal FazelabDiscount { get; init; }
        public decimal AbonmanAbDiscount { get; init; }
        public decimal AbonmanFazelabDiscount { get; init; }
        public decimal AvarezDiscount { get; init; }
        public decimal JavaniDiscount { get; init; }
        public decimal BoodjeDiscount { get; init; }
        public decimal MaliatDiscount { get; init; }

        public MeterReadingWithAbBahaResultUpdateDto(int id, double sumItems, double sumItemsBeforeDiscount, double discountsum, double consumption, double monthlyConsumption)
        {
            Id = id;
            SumItems = sumItems;
            SumItemsBeforeDiscount = sumItemsBeforeDiscount;
            DiscountSum = discountsum;
            Consumption = consumption;
            MonthlyConsumption = monthlyConsumption;
        }
    }
}
