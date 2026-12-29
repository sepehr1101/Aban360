using Aban360.OldCalcPool.Domain.Constants;

namespace Aban360.OldCalcPool.Domain.Features.WaterReturn.Dto.Queries
{
    public record ReturnBillManualInputDto
    {
        public string BillId { get; set; }
        public string FromDateJalali { get; set; }
        public string ToDateJalali { get; set; }
        public string? MinutesNumber { get; set; }
        public int ReturnCauseId { get; set; }
        public ReturnBillManualTypeEnum ReturnType { get; set; }
        public bool IsConfirm { get; set; }
        public string? Description { get; set; }
        public long Item1 { get; set; }
        public long Item2 { get; set; }
        public long Item3 { get; set; }
        public long Item4 { get; set; }
        public long Item5 { get; set; }
        public long Item6 { get; set; }
        public long Item10 { get; set; }
        public long Item11 { get; set; }
        public long Item13 { get; set; }
        public long Item14 { get; set; }
        public long Item16 { get; set; }
    }
}
