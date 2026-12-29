namespace Aban360.OldCalcPool.Domain.Constants;

public readonly record struct WaterReturnDebt(string? Type, decimal Elat, decimal Amount)
{
    public bool IsPositiveModification => Type?.Trim() == "4" && Elat == 1;
    public long OnConfirmation => -OnRemoval;
    public long OnRemoval => IsPositiveModification ? -(long)Amount : (long)Amount;
}
