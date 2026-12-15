using Aban360.Common.BaseEntities;

namespace Aban360.ClaimPool.Domain.Features.Request.Dto.Queries
{
    public record BrokerInfoGetDto
    {
        public int RegionId { get; set; }
        public string RegionTitle { get; set; }
        public int ZoneId { get; set; }
        public string ZoneTitle { get; set; }
        public Guid TrackId { get; set; }
        public string BillId { get; set; }
        public int TrackNumber { get; set; }
        public string NeighbourBillId { get; set; }
        public string NationalCode { get; set; }
        public string Address { get; set; }
        public string NotificationNumber { get; set; }
        public string MobileNumber { get; set; }
        public string FirstName { get; set; }
        public string Surname { get; set; }
        public int Siphon100 { get; set; }
        public int Siphon125 { get; set; }
        public int Siphon150 { get; set; }
        public int Siphon200 { get; set; }
        public int MainSiphon { get; set; }
        public int CommonSiphon { get; set; }
        public string MeterDiameterTitle { get; set; }
        public int MeterDiameterId { get; set; }
        public int KitId { get; set; }
        public string KitTitle { get; set; }
        public int CounterType { get; set; }
        public string? CounterTypeTitle { get; set; }
        public int BrokerId { get; set; }
        public string BrokerTitle { get; set; }
        public IEnumerable<NumericDictionary> ServiceSelected { get; set; }

    }
}
