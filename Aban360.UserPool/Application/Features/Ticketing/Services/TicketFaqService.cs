using Aban360.Common.ApplicationUser;
using Aban360.Common.Exceptions;
using Aban360.UserPool.Application.Exceptions;
using Aban360.UserPool.Application.Features.Ticketing.Services.Implementations;
using Aban360.UserPool.Domain.Features.Ticketing.Dto.Commands;
using Aban360.UserPool.Domain.Features.Ticketing.Dto.Queries;
using Aban360.UserPool.Domain.Features.Ticketing.Entities;
using Aban360.UserPool.Persistence.Features.Ticketing.Queries.Contracts;
using FluentValidation;

namespace Aban360.UserPool.Application.Features.Ticketing.Services;

public interface ITicketFaqService
{
    Task<ICollection<TicketFaqGetDto>> GetActiveAsync(IAppUser user, CancellationToken cancellationToken);
    Task<ICollection<TicketFaqGetDto>> GetManagementListAsync(IAppUser user, CancellationToken cancellationToken);
    Task<TicketFaqGetDto> GetManagementAsync(int id, IAppUser user, CancellationToken cancellationToken);
    Task<TicketFaq> CreateAsync(TicketFaqSaveDto input, IAppUser user, CancellationToken cancellationToken);
    Task UpdateAsync(int id, TicketFaqSaveDto input, IAppUser user, CancellationToken cancellationToken);
    Task DeleteAsync(int id, IAppUser user, CancellationToken cancellationToken);
}

internal sealed class TicketFaqService(ITicketFaqRepository repository, IValidator<TicketFaqSaveDto> validator) : ITicketFaqService
{
    public async Task<ICollection<TicketFaqGetDto>> GetActiveAsync(IAppUser user, CancellationToken cancellationToken)
    {
        EnsureAuthenticated(user);
        return (await repository.GetList(true, cancellationToken)).Select(Map).ToList();
    }

    public async Task<ICollection<TicketFaqGetDto>> GetManagementListAsync(IAppUser user, CancellationToken cancellationToken)
    {
        EnsureAdmin(user);
        return (await repository.GetList(false, cancellationToken)).Select(Map).ToList();
    }

    public async Task<TicketFaqGetDto> GetManagementAsync(int id, IAppUser user, CancellationToken cancellationToken)
    {
        EnsureAdmin(user);
        TicketFaq faq = await GetExisting(id, false, cancellationToken);
        return Map(faq);
    }

    public async Task<TicketFaq> CreateAsync(TicketFaqSaveDto input, IAppUser user, CancellationToken cancellationToken)
    {
        EnsureAdmin(user);
        await TicketHandlerValidation.Validate(validator, input, cancellationToken);
        DateTime now = DateTime.UtcNow;
        TicketFaq faq = new()
        {
            CreatedAt = now,
            CreatedByUserId = user.UserId,
            UpdatedAt = now,
            UpdatedByUserId = user.UserId
        };
        Apply(faq, input);
        await repository.Add(faq, cancellationToken);
        return faq;
    }

    public async Task UpdateAsync(int id, TicketFaqSaveDto input, IAppUser user, CancellationToken cancellationToken)
    {
        EnsureAdmin(user);
        await TicketHandlerValidation.Validate(validator, input, cancellationToken);
        TicketFaq faq = await GetExisting(id, true, cancellationToken);
        Apply(faq, input);
        Touch(faq, user);
    }

    public async Task DeleteAsync(int id, IAppUser user, CancellationToken cancellationToken)
    {
        EnsureAdmin(user);
        TicketFaq faq = await GetExisting(id, true, cancellationToken);
        Touch(faq, user);
        faq.IsActive = false;
        faq.DeletedAt = faq.UpdatedAt;
    }

    private async Task<TicketFaq> GetExisting(int id, bool tracked, CancellationToken cancellationToken)
        => id > 0 ? await repository.Get(id, tracked, cancellationToken) ?? throw new InvalidIdException()
            : throw new InvalidIdException();

    private static void Apply(TicketFaq faq, TicketFaqSaveDto input)
    {
        faq.Question = input.Question.Trim();
        faq.Answer = input.Answer.Trim();
        faq.SortOrder = input.SortOrder;
        faq.IsActive = input.IsActive;
    }

    private static void Touch(TicketFaq faq, IAppUser user)
    {
        faq.UpdatedAt = DateTime.UtcNow;
        faq.UpdatedByUserId = user.UserId;
    }

    private static TicketFaqGetDto Map(TicketFaq faq) => new()
    {
        Id = faq.Id,
        Question = faq.Question,
        Answer = faq.Answer,
        SortOrder = faq.SortOrder,
        IsActive = faq.IsActive
    };

    private static void EnsureAuthenticated(IAppUser user)
    {
        if (user is null || user.UserId == Guid.Empty)
            throw new CustomValidationException("کاربر جاری نامعتبر است.");
    }

    private static void EnsureAdmin(IAppUser user)
    {
        EnsureAuthenticated(user);
        if (!user.IsAdmin)
            throw new CustomValidationException("فقط مدیر سامانه مجاز به مدیریت سوالات پرتکرار است.");
    }
}
