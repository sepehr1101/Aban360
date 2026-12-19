using Aban360.SystemPool.Application.Features.Logging.Services;
using Aban360.SystemPool.Domain.Features.Logging.Dto.Input;
using Microsoft.AspNetCore.Mvc;

namespace Aban360.Api.Controllers.V1.SystemPool.Logging.Queries;

[Route("v1/logging/http-requests")]
public sealed class HttpRequestDashboardController(IHttpLogQueriesService httpLogQueriesService, IConfiguration configuration) : BaseController
{
    [HttpGet("top-users")]
    public Task<IActionResult> TopUsers([FromQuery] HttpRequestReportInput input, CancellationToken cancellationToken)
        => Report(input, HttpRequestReportKind.TopUsers, cancellationToken);

    [HttpGet("slow-routes")]
    public Task<IActionResult> SlowRoutes([FromQuery] HttpRequestReportInput input, CancellationToken cancellationToken)
        => Report(input, HttpRequestReportKind.SlowRoutes, cancellationToken);

    [HttpGet("error-rates")]
    public Task<IActionResult> ErrorRates([FromQuery] HttpRequestReportInput input, CancellationToken cancellationToken)
        => Report(input, HttpRequestReportKind.ErrorRates, cancellationToken);

    private async Task<IActionResult> Report(HttpRequestReportInput input, HttpRequestReportKind kind, CancellationToken cancellationToken)
    {
        string? role = configuration["ApiSettings:AdminRoleName"];
        if (string.IsNullOrWhiteSpace(role) || !User.IsInRole(role))
            return Forbid();
        return Ok(await httpLogQueriesService.HttpRequestReportAsync(input, kind, cancellationToken));
    }
}
