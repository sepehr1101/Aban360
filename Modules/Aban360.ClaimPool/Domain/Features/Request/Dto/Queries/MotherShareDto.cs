namespace Aban360.ClaimPool.Domain.Features.Request.Dto.Queries;

public sealed record MotherShareDto
{
    public int DomesticUnit { get; set; }
    public int CommercialUnit { get; set; }
    public int OtherUnit { get; set; }
    public int ContractualCapacity { get; set; }

    public bool HasShare => DomesticUnit != 0 || CommercialUnit != 0 || OtherUnit != 0 || ContractualCapacity != 0;
}
