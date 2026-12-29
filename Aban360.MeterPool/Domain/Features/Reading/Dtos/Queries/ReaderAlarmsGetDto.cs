namespace Aban360.MeterPool.Domain.Features.Reading.Dtos.Queries
{
    public record ReaderAlarmsGetDto
    {
        public bool IsNotNormalDeletionState{ get; set; }
        public bool IsMalfunctionCounterState { get; set; }
        public bool IsCloseCounterState { get; set; }
        public bool IsConstructionBranchType { get; set; }
        public ReaderAlarmsGetDto(bool isNotNormalDeletionState, bool isMalfunctionCounterState, bool isCloseCounterState, bool isConstructionBranchType)
        {                      
            IsNotNormalDeletionState = isNotNormalDeletionState;
            IsMalfunctionCounterState = isMalfunctionCounterState;
            IsCloseCounterState = isCloseCounterState;
            IsConstructionBranchType = isConstructionBranchType;    
        }
        public ReaderAlarmsGetDto()
        {
        }
    }
}
