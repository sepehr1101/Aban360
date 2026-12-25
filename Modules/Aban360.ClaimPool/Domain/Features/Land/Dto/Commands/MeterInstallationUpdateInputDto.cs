namespace Aban360.ClaimPool.Domain.Features.Land.Dto.Commands
{
    public record MeterInstallationUpdateInputDto
    {
        public int Id { get; set; }
        public int ZoneId { get; set; }
        public int CustomerNumber { get; set; }
        public string BillId { get; set; }
        public string? MeterInstallationDateJalali { get; set; }
        public string? SiphonInstallationDateJalali { get; set; }
        public string? MeterRequestDateJalali { get; set; }
        public string? SiphonRequestDateJalali { get; set; }
    }
}
