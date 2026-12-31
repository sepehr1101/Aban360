namespace Aban360.ClaimPool.Domain.Features.Request.Dto.Commands
{
    public sealed record BrokerKitUpdateInputDto(Guid TrackId, int KitId);
    public sealed record BrokerKitUpdateDto(int KitId);
}
