namespace Aban360.CalculationPool.Domain.Features.Bill.Dtos.Queries;

public record AdvancePaymentOutputDto
{
    public string Title { get; init; } = "علی الحساب";
    public string BillId { get; init; } = string.Empty;
    public string PaymentId { get; init; } = string.Empty;
    public long Amount { get; init; }
    public string FirstName { get; init; } = string.Empty;
    public string Surname { get; init; } = string.Empty;
    public string FullName { get; init; } = string.Empty;
    public string DateJalali { get; init; } = string.Empty;
    public string Time { get; init; } = string.Empty;
    public string RegionTitle { get; init; } = string.Empty;
    public string ZoneTitle { get; init; } = string.Empty;
}
