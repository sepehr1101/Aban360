namespace Aban360.MeterPool.Domain.Features.Reading.Dtos.Queries
{
    public record ReaderAlarmsGetDto
    {
        public bool IsNoramalDeletionState{ get; set; }
        public bool IsMalfunctionCounterState { get; set; }
        public bool IsCloseCounterState { get; set; }
        public bool IsConstructionBranchType { get; set; }
        public ReaderAlarmsGetDto(bool isNoramalDeletionState, bool isMalfunctionCounterState, bool isCloseCounterState, bool isConstructionBranchType)
        {                      
            IsNoramalDeletionState = isNoramalDeletionState;
            IsMalfunctionCounterState = isMalfunctionCounterState;
            IsCloseCounterState = isCloseCounterState;
            IsConstructionBranchType = isConstructionBranchType;    
        }
        public ReaderAlarmsGetDto()
        {
        }
    }
}
