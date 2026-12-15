using Aban360.Common.ApplicationUser;
using Aban360.Common.Categories.ApiResponse;
using Aban360.UserPool.Application.Features.Ticketing.Services;
using Aban360.UserPool.Domain.Features.Ticketing.Dto.Commands;
using Aban360.UserPool.Domain.Features.Ticketing.Dto.Queries;
using Aban360.UserPool.Domain.Features.Ticketing.Entities;
using Aban360.UserPool.Persistence.Contexts.UnitOfWork;
using Microsoft.AspNetCore.Mvc;

namespace Aban360.Api.Controllers.V1.UserPool.Ticketing;

[Route("v1/ticket-faq")]
public sealed class TicketFaqController(IUnitOfWork uow, ITicketFaqService service) : BaseController
{
    [HttpGet("list")]
    [ProducesResponseType(typeof(ApiResponseEnvelope<ICollection<TicketFaqGetDto>>), StatusCodes.Status200OK)]
    public async Task<IActionResult> List(CancellationToken cancellationToken)
        => Ok(await service.GetActiveAsync(CurrentUser, cancellationToken));

    [HttpGet("admin/list")]
    [ProducesResponseType(typeof(ApiResponseEnvelope<ICollection<TicketFaqGetDto>>), StatusCodes.Status200OK)]
    public async Task<IActionResult> ManagementList(CancellationToken cancellationToken)
    {
        IAppUser user = CurrentUser;
        if (!user.IsAdmin)
            return Forbid();

        return Ok(await service.GetManagementListAsync(user, cancellationToken));
    }

    [HttpGet("admin/read/{id:int}")]
    [ProducesResponseType(typeof(ApiResponseEnvelope<TicketFaqGetDto>), StatusCodes.Status200OK)]
    public async Task<IActionResult> ManagementRead(int id, CancellationToken cancellationToken)
    {
        IAppUser user = CurrentUser;
        if (!user.IsAdmin)
            return Forbid();

        return Ok(await service.GetManagementAsync(id, user, cancellationToken));
    }

    [HttpPost("create")]
    [ProducesResponseType(typeof(ApiResponseEnvelope<int>), StatusCodes.Status200OK)]
    public async Task<IActionResult> Create([FromBody] TicketFaqSaveDto input, CancellationToken cancellationToken)
    {
        IAppUser user = CurrentUser;
        if (!user.IsAdmin)
            return Forbid();

        TicketFaq faq = await service.CreateAsync(input, user, cancellationToken);
        await uow.SaveChangesAsync(cancellationToken);
        return Ok(faq.Id);
    }

    [HttpPost("update/{id:int}")]
    [ProducesResponseType(typeof(ApiResponseEnvelope<int>), StatusCodes.Status200OK)]
    public async Task<IActionResult> Update(int id, [FromBody] TicketFaqSaveDto input, CancellationToken cancellationToken)
    {
        IAppUser user = CurrentUser;
        if (!user.IsAdmin)
            return Forbid();

        await service.UpdateAsync(id, input, user, cancellationToken);
        await uow.SaveChangesAsync(cancellationToken);
        return Ok(id);
    }

    [HttpDelete("delete/{id:int}"), HttpPost("delete/{id:int}")]
    [ProducesResponseType(typeof(ApiResponseEnvelope<int>), StatusCodes.Status200OK)]
    public async Task<IActionResult> Delete(int id, CancellationToken cancellationToken)
    {
        IAppUser user = CurrentUser;
        if (!user.IsAdmin)
            return Forbid();

        await service.DeleteAsync(id, user, cancellationToken);
        await uow.SaveChangesAsync(cancellationToken);
        return Ok(id);
    }
}
