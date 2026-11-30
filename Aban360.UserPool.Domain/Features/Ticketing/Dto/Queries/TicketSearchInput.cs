namespace Aban360.UserPool.Domain.Features.Ticketing.Dto.Queries
{
    public class TicketSearchInput
    {
        public Guid? CreatedByUserId { get; set; }
        public Guid? AssignedToUserId { get; set; }
        public short? StatusId { get; set; }
        public string? SearchText { get; set; }
        public DateTime? FromDate { get; set; }
        public DateTime? ToDateExclusive { get; set; }
        public int PageNumber { get; set; } = 1;
        public int PageSize { get; set; } = 20;
        public List<TicketSortCriterion>? Sort { get; set; }
    }
}
