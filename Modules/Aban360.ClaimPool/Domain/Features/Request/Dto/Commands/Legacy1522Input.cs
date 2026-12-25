namespace Aban360.ClaimPool.Domain.Features.Request.Dto.Commands;

// Match the old IVR JSON fields, including the original spelling of RegisterDuplicte.
public sealed record Legacy1522Input
{
    public int ServiceId { get; init; }
    public string? CId { get; init; }
    public string? NeighbourBillId { get; init; }
    public string? BillId { get; init; }
    public string? NationalId { get; init; }
    public string? NotificationMobile { get; init; }
    public string? Voice { get; init; }
    public bool RegisterDuplicte { get; init; }
    public int? CounterNumber { get; init; }
    public int? Empty { get; init; }
}

public sealed record Legacy1522Sms(string Mobile, string Text, Guid CorrelationId);

public sealed record Legacy1522Result(int StatusCode, string Message,
    IReadOnlyList<Legacy1522Sms> Messages, int? RegisteredTrackNumber = null,
    Legacy1522Sms? RegistrationSms = null);
