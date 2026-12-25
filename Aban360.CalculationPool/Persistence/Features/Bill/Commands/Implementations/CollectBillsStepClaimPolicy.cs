using Aban360.CalculationPool.Domain.Constants;
using Aban360.CalculationPool.Domain.Features.Bill.Dtos.Commands;

namespace Aban360.CalculationPool.Persistence.Features.Bill.Commands.Implementations;

public sealed record CollectBillsStepClaim(int Id, int StepId, DateTime? FinishDateTime, string? Description, string? FileName)
{
    public CollectBillsStepClaim() : this(0, 0, null, null, null) { }
}

public static class CollectBillsStepClaimPolicy
{
    public const string RetryMarker = "[PRE-UPLOAD-RETRY]";

    public static bool CanStart(CollectBillsDetailInsertDto step, IReadOnlyCollection<CollectBillsStepClaim> claims)
    {
        int initialize = (int)CollectBillStepEnum.Initialize;
        int createZip = (int)CollectBillStepEnum.CreateZip;
        int upload = (int)CollectBillStepEnum.Upload;
        CollectBillsStepClaim? previous = claims.Where(c => c.StepId == step.StepId).MaxBy(c => c.Id);
        CollectBillsStepClaim? last = claims.MaxBy(c => c.Id);
        bool preUploadInProgress = claims.Any(c => c.StepId < upload && c.FinishDateTime is null);
        if (step.StepId < upload)
        {
            if (preUploadInProgress || claims.Any(c => c.StepId >= upload)) return false;
            if (step.StepId == createZip && IsRecoverable(claims.Where(c => c.StepId == initialize).MaxBy(c => c.Id))) return false;
            if (previous is null) return true;
            // Only acknowledged local failures or empty exports may be repeated. Unknown/crashed work remains blocked.
            return step.StepId == initialize ? IsRecoverable(last) : IsRecoverable(previous);
        }
        if (previous is not null) return false;
        if (step.StepId == upload)
        {
            if (preUploadInProgress) return false;
            CollectBillsStepClaim? latestZip = claims.Where(c => c.StepId == createZip).MaxBy(c => c.Id);
            CollectBillsStepClaim? latestInitialize = claims.Where(c => c.StepId == initialize).MaxBy(c => c.Id);
            if (latestZip is not null && (IsRecoverable(latestZip) ||
                (latestInitialize is not null && latestInitialize.Id > latestZip.Id) ||
                (!string.IsNullOrEmpty(latestZip.FileName) && !string.Equals(latestZip.FileName, step.FileName, StringComparison.Ordinal))))
                return false;
        }
        return true;
    }

    private static bool IsRecoverable(CollectBillsStepClaim? claim) => claim?.FinishDateTime is not null &&
        claim.Description?.StartsWith(RetryMarker, StringComparison.Ordinal) == true;
}

