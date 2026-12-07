using Aban360.UserPool.Domain.Features.Ticketing.Dto.Queries;

namespace Aban360.UserPool.Application.Features.Ticketing.Validations
{
    internal static class TicketSortValidation
    {
        internal const string ErrorMessage = "ستون مرتب‌سازی باید مجاز و یکتا و جهت آن asc یا desc باشد.";

        internal static bool IsValid(List<TicketSortCriterion>? sort, params string[] fields)
        {
            if (sort is null)
                return true;
            if (sort.Count > fields.Length)
                return false;

            HashSet<string> usedFields = new(StringComparer.Ordinal);
            foreach (TicketSortCriterion? criterion in sort)
            {
                if (criterion?.Field is not string field || !fields.Contains(field) ||
                    criterion.Direction is not ("asc" or "desc") || !usedFields.Add(field))
                    return false;
            }

            return true;
        }
    }
}
