using Aban360.UserPool.Domain.Features.Ticketing.Entities;
using Aban360.UserPool.Persistence.Contexts.UnitOfWork;
using Aban360.UserPool.Persistence.Features.Ticketing.Queries.Contracts;
using Microsoft.EntityFrameworkCore;

namespace Aban360.UserPool.Persistence.Features.Ticketing.Queries.Implementations;

internal sealed class TicketFaqRepository(IUnitOfWork uow) : ITicketFaqRepository
{
    private readonly DbSet<TicketFaq> _faqs = uow.Set<TicketFaq>();

    public async Task<ICollection<TicketFaq>> GetList(bool activeOnly, CancellationToken cancellationToken)
    {
        IQueryable<TicketFaq> query = _faqs.AsNoTracking().Where(faq => faq.DeletedAt == null);
        if (activeOnly)
            query = query.Where(faq => faq.IsActive);

        return await query.OrderBy(faq => faq.SortOrder).ThenBy(faq => faq.Id).ToListAsync(cancellationToken);
    }

    public Task<TicketFaq?> Get(int id, bool tracked, CancellationToken cancellationToken)
    {
        IQueryable<TicketFaq> query = tracked ? _faqs : _faqs.AsNoTracking();
        return query.SingleOrDefaultAsync(faq => faq.Id == id && faq.DeletedAt == null, cancellationToken);
    }

    public async Task Add(TicketFaq entity, CancellationToken cancellationToken)
        => await _faqs.AddAsync(entity, cancellationToken);
}
