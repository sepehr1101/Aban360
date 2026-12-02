using System.Linq.Expressions;
using Aban360.UserPool.Domain.Features.Ticketing.Dto.Queries;
using Aban360.UserPool.Domain.Features.Ticketing.Entities;

namespace Aban360.UserPool.Persistence.Features.Ticketing.Queries.Implementations
{
    internal static class TicketQueryOrder
    {
        internal static IOrderedQueryable<Ticket> Apply(IQueryable<Ticket> query, List<TicketSortCriterion>? sort)
        {
            if (sort is null || sort.Count == 0)
                return query.OrderByDescending(ticket => ticket.CreatedAt).ThenByDescending(ticket => ticket.Id);

            IOrderedQueryable<Ticket>? ordered = null;
            foreach (TicketSortCriterion criterion in sort)
            {
                bool descending = criterion.Direction == "desc";
                ordered = criterion.Field switch
                {
                    "createdAt" => Order(query, ordered, ticket => ticket.CreatedAt, descending),
                    "ticketNumber" => Order(query, ordered, ticket => ticket.TicketNumber, descending),
                    "subject" => Order(query, ordered, ticket => ticket.Subject, descending),
                    "statusId" => Order(query, ordered, ticket => ticket.StatusId, descending),
                    _ => throw new ArgumentException("Unsupported ticket sort field.", nameof(sort)),
                };
            }

            return sort[^1].Direction == "desc"
                ? ordered!.ThenByDescending(ticket => ticket.Id)
                : ordered!.ThenBy(ticket => ticket.Id);
        }

        private static IOrderedQueryable<Ticket> Order<TKey>(
            IQueryable<Ticket> query,
            IOrderedQueryable<Ticket>? ordered,
            Expression<Func<Ticket, TKey>> key,
            bool descending)
        {
            if (ordered is null)
                return descending ? query.OrderByDescending(key) : query.OrderBy(key);

            return descending ? ordered.ThenByDescending(key) : ordered.ThenBy(key);
        }
    }
}
