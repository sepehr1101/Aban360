namespace Aban360.MeterPool.Domain.Features.Reading.Dtos.Queries
{
    public record BlockByLastStepGetDataOutputDto
    {
        public Guid Id { get; set; }
        public Guid BoundId { get; set; }
        public int ReadingBlockId { get; set; }
        public string ReadingBlockTitle { get; set; } = null!;
        public string FromReadingNumber { get; set; } = null!;
        public string ToReadingNumber { get; set; } = null!;
        public int CustomerCount { get; set; }
        public int OrderDigit { get; set; }
        public string OrderPersian { get; set; } = null!;
        public int LatestFlowStepId { get; set; }
        public string LatestFlowStepTitle { get; set; }
        public int CounterReaderCode { get; set; }
        public string CounterReaderName { get; set; }
        public string CounterReaderMobile { get; set; }
        public Guid CounterReaderId { get; set; }
    }
}
