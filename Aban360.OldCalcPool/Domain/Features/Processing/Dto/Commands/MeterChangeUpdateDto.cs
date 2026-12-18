namespace Aban360.OldCalcPool.Domain.Features.Processing.Dto.Commands
{
    public sealed class MeterChangeUpdateDto
    {
        public string BillId { get; set; } = string.Empty;
        public string BodySerial { get; set; } = string.Empty;
        public int? MeterNumber { get; set; }
        public string MeterChangeDateJalali { get; set; } = string.Empty;
    }
}
