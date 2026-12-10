using Aban360.MeterPool.Domain.Features.Management.Entities;

namespace Aban360.MeterPool.Domain.Features.Reading.Dtos.Queries
{
    public record MeterReadingToBeGeneratedDataOutputDto
    {
        public Guid BoundId { get; set; }
        public int ReadingBoundId { get; set; }
        public string ReadingBoundTitle { get; set; }
        public string FromReadingNumber { get; set; }
        public string ToReadingNumber { get; set; }
        public int ReadingPeriodTypeId { get; set; }
        public int ReadingPeriodId { get; set; }
        public int BlockCount { get; set; }
        public int FinishedCount { get; set; }
        public int NotFinishedCount { get; set; }
        public bool IsFinished { get; set; }

    }
}
