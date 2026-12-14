namespace Aban360.ReportPool.Domain.Features.BuiltIns.ServiceLinkTransaction.Outputs
{
    public record SewageWaterRequestDetailDataOutputDto
    {
        public int CustomerNumber { get; set; }
        public string ReadingNumber { get; set; }
        public string BlockCode { get; set; }
        public string FirstName { get; set; }
        public string Surname { get; set; }
        public string UsageTitle { get; set; }
        public string MeterDiameterTitle { get; set; }
        public string SiphonDiameterTitle { get; set; }
        public string Address { get; set; }
        public string ZoneTitle { get; set; }
        public int DomesticUnit { get; set; }
        public int CommercialUnit { get; set; }
        public int OtherUnit { get; set; }
        public int TotalUnit { get; set; }
        public string BillId { get; set; }
        public string UseStateTitle { get; set; }
        public int ContractualCapacity { get; set; }
        public string PhoneNumber { get; set; }
        public string Mobile { get; set; }
        public string MobileNumber { get; set; }
        public string DeletionStateTitle { get; set; }
        public string MeterSerial { get; set; }
        public string NationalCode { get; set; }
        public string PostalCode { get; set; }

        public string RegisterDateJalali { get; set; }
        public string InstallationDateJalali { get; set; }


        public string RequestDate { get; set; }
        public string InstallationDate { get; set; }
        public string RegisterDate { get; set; }
    }
}