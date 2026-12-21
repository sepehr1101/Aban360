namespace Aban360.ClaimPool.Domain.Features.Request.Dto.Queries
{
    public record RequestToRegisterGetDto
    {
        public int RegionId { get; set; }
        public string RegionTitle { get; set; }
        public int ZoneId { get; set; }
        public string ZoneTitle { get; set; }
        public int CustomerNumber { get; set; }
        public string TrackingNumber { get; set; }
        public int TrackNumber { get; set; }
        public string FirstName { get; set; }
        public string Surname { get; set; }
        public string FullName { get; set; }
        public string? NationalCode { get; set; }
        public string? PhoneNumber { get; set; }
        public string? MobileNumber { get; set; }
        public string RequestDateJalali { get; set; }
        public string? Address { get; set; }
        public string? PostalCode { get; set; }
        public string? NeighbourBillId { get; set; }
        public string? NotificationNumber { get; set; }
        public DateTime AmountRegisteredDateTime { get; set; }
        public string AmountRegisteredDateJalali { get; set; }
        public long PardKart { get; set; }
        public long PardVosol { get; set; }

    }
}
