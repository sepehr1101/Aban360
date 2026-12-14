using Aban360.UserPool.Domain.Features.Ticketing.Entities;

namespace Aban360.UserPool.Persistence.Features.Ticketing.Queries.Contracts;

public interface ITicketFaqRepository
{
    Task<ICollection<TicketFaq>> GetList(bool activeOnly, CancellationToken cancellationToken);
    Task<TicketFaq?> Get(int id, bool tracked, CancellationToken cancellationToken);
    Task Add(TicketFaq entity, CancellationToken cancellationToken);
}
