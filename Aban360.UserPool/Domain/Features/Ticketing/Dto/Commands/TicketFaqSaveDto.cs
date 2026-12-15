namespace Aban360.UserPool.Domain.Features.Ticketing.Dto.Commands;

public sealed class TicketFaqSaveDto
{
    public string Question { get; set; } = string.Empty;
    public string Answer { get; set; } = string.Empty;
    public int SortOrder { get; set; }
    public bool IsActive { get; set; } = true;
}
