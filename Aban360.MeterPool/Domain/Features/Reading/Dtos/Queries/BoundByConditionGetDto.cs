namespace Aban360.MeterPool.Domain.Features.Reading.Dtos.Queries
{
    public record BoundByConditionGetDto
    {
        public int ZoneId { get; set; }
        public int Year { get; set; }
        public int ReadingPeriodTypeId { get; set; }
        public int ReadingPeriodId { get; set; }
        public BoundByConditionGetDto(int zoneId, int year, int redingPeriodTypeId, int readingPeriodId)
        {
            ZoneId = zoneId;
            Year = year;
            ReadingPeriodTypeId = redingPeriodTypeId;
            ReadingPeriodId = readingPeriodId;
            ReadingPeriodId = readingPeriodId;
        }
        public BoundByConditionGetDto()
        {
        }
    }
}

