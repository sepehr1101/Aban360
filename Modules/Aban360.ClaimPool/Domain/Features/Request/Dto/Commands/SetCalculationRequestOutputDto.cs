namespace Aban360.ClaimPool.Domain.Features.Request.Dto.Commands
{
    public record SetCalculationRequestOutputDto(int TrackNumber, string? Description, int ServiceGroupId, string ServiceGroupTitle);
}
