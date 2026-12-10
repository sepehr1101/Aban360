using DNTPersianUtils.Core;

namespace Aban360.MeterPool.Domain.Features.Reading.Dtos.Queries
{
    public record BlockByLastStepGetHeaderOutputDto
    {
        public string MaxReadingNumber { get; set; }
        public string MinReadingNumber { get; set; }
        public int RecordCount { get; set; }
        public string Title { get; set; }
        public string ReportDateJalali { get; set; } = DateTime.Now.ToShortPersianDateString();

    }
}
