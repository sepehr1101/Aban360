namespace Aban360.CalculationPool.Domain.Features.Bill.Dtos.Queries;

public record AdvancePaymentInputDto
{
    public string BillId { get; set; } = string.Empty;
    public long Amount { get; set; }
}
