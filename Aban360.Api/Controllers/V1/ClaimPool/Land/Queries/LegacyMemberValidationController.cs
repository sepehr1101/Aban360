using Aban360.Common.Db.Services;
using Aban360.Common.Literals;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Aban360.Api.Controllers.V1.ClaimPool.Land.Queries;

[Route("v1/member")]
public sealed class LegacyMemberValidationController(ICommonMemberQueryService members, ILogger<LegacyMemberValidationController> logger) : BaseController
{
    [AllowAnonymous]
    [HttpGet("is-valid/{billId?}")]
    [ProducesResponseType(typeof(LegacyMemberValidationResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(LegacyMemberValidationResponse), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(LegacyMemberValidationResponse), StatusCodes.Status401Unauthorized)]
    public async Task<IActionResult> IsValid([FromRoute] string? billId, CancellationToken cancellationToken)
    {
        if (!Request.Headers.TryGetValue(LegacyApiKey.HeaderName, out Microsoft.Extensions.Primitives.StringValues apiKey)
            || apiKey.Count != 1 || !string.Equals(apiKey[0], LegacyApiKey.Value, StringComparison.Ordinal))
            return StatusCode(StatusCodes.Status401Unauthorized, new LegacyMemberValidationResponse("احراز هویت با خطا روبرو شد.", 401));

        LegacyMemberValidationResponse notFound = new("شناسه قبض صحیح نیست", 404);
        if (string.IsNullOrWhiteSpace(billId))
            return NotFound(notFound);

        try
        {
            if (await members.Get(billId, hasException: false) is null)
                return NotFound(notFound);

            // Deliberately return the legacy contract, not the normal Rayab envelope.
            return StatusCode(StatusCodes.Status200OK, new LegacyMemberValidationResponse("شناسه پیدا شد", 200));
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception exception)
        {
            logger.LogError(exception, "Legacy member validation failed.");
            return NotFound(notFound);
        }
    }
}

public sealed record LegacyMemberValidationResponse(string Message, int ErrorCode);
