namespace Aban360.LocationPool.Domain.Features.MainHierarchy.Dto.Queries
{
    public record ReadingBoundGetDto
    {
        public int Id { get; set; }
        public string Title { get; set; } = null!;
        public int ZoneId { get; set; }
        public string ZoneTitle { get; set; }
        public string FromReadingNumber { get; set; } = null!;
        public string ToReadingNumber { get; set; } = null!;
        public int CustomerCount { get; set; }
        public bool IsValid { get; set; }
        public bool IsGenerated { get; set; }
    }
}
