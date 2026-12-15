namespace Aban360.UserPool.Domain.Features.Ticketing.Dto.Queries;

public sealed class TicketFaqGetDto
{
    public int Id { get; set; }
    public string Question { get; set; } = null!;
    public string Answer { get; set; } = null!;
    public int SortOrder { get; set; }
    public bool IsActive { get; set; }
}
