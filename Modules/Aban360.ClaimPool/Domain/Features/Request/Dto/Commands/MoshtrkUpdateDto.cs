using DNTPersianUtils.Core;

namespace Aban360.ClaimPool.Domain.Features.Request.Dto.Commands
{
    public record MoshtrkUpdateDto
    {
        public Guid TrackingId { get; set; }
        public int TrackNumber { get; set; }
        public int ServiceGroupId { get; set; }//sale || afterSale
        public string StringTrackNumber { get; set; }
        public string? BillId { get; set; }
        public int CustomerNumber { get; set; }
        public string NeighbourBillId { get; set; }
        public int ZoneId { get; set; }
        public string NotificationMobile { get; set; }
        public int UsageId { get; set; }
        public int MeterDiameterId { get; set; }
        public int BranchTypeId { get; set; }
        public int DiscountTypeId { get; set; }
        public Guid? TrackingResultId { get; set; }//

        public string PhoneNumber { get; set; }
        public string MobileNumber { get; set; }
        public string FirstName { get; set; }
        public string Surname { get; set; }

        public int Premises { get; set; }
        public int ImprovementOverall { get; set; }
        public int ImprovementDomestic { get; set; }
        public int ImprovementCommertial { get; set; }
        public int Siphon100 { get; set; }
        public int Siphon125 { get; set; }
        public int Siphon150 { get; set; }
        public int Siphon200 { get; set; }
        public int MainSiphon { get; set; }
        public int CommonSiphon { get; set; }

        public int ContractualCapacity { get; set; }
        public int HouseValue { get; set; }
        public int CommertialUnit { get; set; }
        public int DomesticUnit { get; set; }
        public int OtherUnit { get; set; }
        public int SewageOtherUnit { get; set; }
        public int SewageDomesticUnit { get; set; }
        public int SewageCommercialUnit { get; set; }
        public int SewageContractualCapacity { get; set; }
        public int DiscountCount { get; set; }
        public string NationalCode { get; set; }
        public string FatherName { get; set; }
        public string PostalCode { get; set; }
        public bool IsNonPermanent { get; set; }
        public string Address { get; set; }

        public string PreViewId { get; set; }
        public int CounterType { get; set; }
        public int InstallAgentState { get; set; }
        public string BlockId { get; set; }
        public string CurrentDateJalali { get; set; } = DateTime.Now.ToShortPersianDateString();

        public int s0 { get; set; }
        public int s1 { get; set; }
        public int s2 { get; set; }
        public int s3 { get; set; }
        public int s4 { get; set; }
        public int s5 { get; set; }
        public int s8 { get; set; }
        public int s9 { get; set; }
        public int s10 { get; set; }
        public int s11 { get; set; }
        public int s12 { get; set; }
        public int s13 { get; set; }
        public int s14 { get; set; }
        public int s15 { get; set; }
        public int s16 { get; set; }
        public int s17 { get; set; }
        public int s18 { get; set; }
        public int s19 { get; set; }
        public int s20 { get; set; }
        public int s21 { get; set; }
        public int s22 { get; set; }
        public int s23 { get; set; }
        public int s24 { get; set; }
        public int s25 { get; set; }
        public int s26 { get; set; }
        public int s27 { get; set; }
        public int s28 { get; set; }
        public int s29 { get; set; }
        public int s30 { get; set; }
        public int s31 { get; set; }
        public int s32 { get; set; }
        public int s33 { get; set; }
        public int s34 { get; set; }
        public int s35 { get; set; }
        public int s36 { get; set; }
        public int s37 { get; set; }
        public int s38 { get; set; }
        public int s39 { get; set; }
        public int s40 { get; set; }
        public int s41 { get; set; }
        public int s42 { get; set; }
        public int s43 { get; set; }
        public int s44 { get; set; }
        public int s45 { get; set; }
        public int s46 { get; set; }
        public int s47 { get; set; }
        public int s48 { get; set; }
    } 
}
