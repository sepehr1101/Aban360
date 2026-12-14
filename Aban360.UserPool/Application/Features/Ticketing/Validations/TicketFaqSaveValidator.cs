using Aban360.UserPool.Application.Features.Auth.Validations;
using Aban360.UserPool.Domain.Features.Ticketing.Dto.Commands;
using FluentValidation;

namespace Aban360.UserPool.Application.Features.Ticketing.Validations;

public sealed class TicketFaqSaveValidator : BaseValidator<TicketFaqSaveDto>
{
    public TicketFaqSaveValidator()
    {
        RuleFor(dto => dto.Question).NotEmpty().MaximumLength(500);
        RuleFor(dto => dto.Answer).NotEmpty().MaximumLength(10000);
        RuleFor(dto => dto.SortOrder).GreaterThanOrEqualTo(0);
    }
}
