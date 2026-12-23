namespace Aban360.CalculationPool.Domain.Features.Sale.Dto.Input;

public sealed record NewSaleComparisonInputDto
{
    public string FromDate { get; set; } = string.Empty;
    public string ToDate { get; set; } = string.Empty;
    public int ZoneId { get; set; }
}
