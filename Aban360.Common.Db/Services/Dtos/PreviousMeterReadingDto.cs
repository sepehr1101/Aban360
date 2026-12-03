namespace Aban360.Common.Db.Services.Dtos
{
    public sealed record PreviousMeterReadingDto
    {
        public int PreviousNumber { get; set; }
        public string PreviousDateJalali { get; set; } = default!;
    }
}
