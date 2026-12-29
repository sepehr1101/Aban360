namespace Aban360.OldCalcPools.Domain.Features.WaterReturn.Dto.Queries
{
    public record RepairByMainInfoGetDto
    {
        public int ZoneId { get; set; }
        public int CustomerNumber { get; set; }
        public int PreviousNumber { get; set; }
        public int CurrentNumber { get; set; }
        public string PreviousDateJalali { get; set; }
        public string CurrentDateJalali { get; set; }
        public int Duration { get; set; }
    }
}

