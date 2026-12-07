using Aban360.OldCalcPool.Domain.Features.Processing.Dto.Queries.Input;
using DNTPersianUtils.Core;
using Microsoft.VisualBasic;

namespace Aban360.OldCalcPool.Domain.Features.Processing.Dto.Queries.Output
{
    public record CustomerInfoOutputDto
    {
        public string? ZoneTitle { get; set; }
        public int ZoneId { get; set; }
        public int Radif { get; set; }
        public string BillId { get; set; } = default!;
        public int BranchType { get; set; }
        public int UsageId { get; set; }
        public string? UsageTitle { get; set; }
        public string? FullName { get; set; }
        public int DomesticUnit { get; set; }
        public int CommertialUnit { get; set; }        
        public int OtherUnit { get; set; }
        public int UnitAll
        {
            get
            {
                return (DomesticUnit + CommertialUnit + OtherUnit) > 1 ?
                       (DomesticUnit + CommertialUnit + OtherUnit) : 1;
            }
        }
        public int PureDomesticUnit
        {
            get { return (DomesticUnit - EmptyUnit + HouseholdNumber) < 1 ? 1 : (DomesticUnit - EmptyUnit + HouseholdNumber); }
        }
        public int DomesticUnitForHousehold
        {
            get
            {
                if (HouseholdNumber == 0)
                {
                    return 0;
                }
                if(string.IsNullOrEmpty(HouseholdDate))
                {
                    return 0;
                }
                DateOnly? householdDateTmp = HouseholdDate.ToGregorianDateOnly();
                if (!householdDateTmp.HasValue)
                {
                    return 0;
                }
                if (householdDateTmp.Value.AddYears(1) < (HouseholdReferenceDate ?? DateOnly.FromDateTime(DateAndTime.Now)))
                {
                    return 0;
                }
                return HouseholdNumber > 1 ? HouseholdNumber : (DomesticUnit - EmptyUnit) > 1 ? (DomesticUnit - EmptyUnit) : 1; 
            }
        }
        public int EmptyUnit { get; set; }
        public string WaterInstallationDateJalali { get; set; } = default!;
        public string? SewageInstallationDateJalali { get; set; }
        public string WaterRegisterDate { get; set; } = default!;
        public string? SewageRegisterDate { get; set; }
        public int WaterCount { get; set; }
        public int SewageCalcState { get; set; }
        public int ContractualCapacity { get; set; }
        public int HouseholdNumber { get; set; }
        public string? HouseholdDate { get; set; }
        internal DateOnly? HouseholdReferenceDate { get; }
        public string ReadingNumber { get; set; }=default!;
        public string? VillageId { get; set; }
        public bool IsSpecial { get; set; }
        public int MeterDiameterId { get; set; }
        public int VirtualCategoryId { get; set; }

        public CustomerInfoOutputDto()
        {
            
        }
        public CustomerInfoOutputDto(MeterImaginaryInputDto input) : this(input, null)
        {
        }

        internal CustomerInfoOutputDto(MeterImaginaryInputDto input, DateOnly? householdReferenceDate)
        {
            HouseholdReferenceDate = householdReferenceDate;
            int tmpHouseholdNumber = input.CustomerInfo.HouseholdNumber ?? 0;
            DateOnly? householdDateTmp = input.CustomerInfo.HouseholdDate.ToGregorianDateOnly();
            bool isHouseholdDateCorrect = householdDateTmp.HasValue;

            ZoneId = input.CustomerInfo.ZoneId;
            Radif = input.CustomerInfo.Radif ?? 0;
            BranchType = input.CustomerInfo.BranchType;
            UsageId = input.CustomerInfo.UsageId;
            DomesticUnit = input.CustomerInfo.DomesticUnit;
            CommertialUnit = input.CustomerInfo.CommertialUnit;
            OtherUnit = input.CustomerInfo.OtherUnit;
            EmptyUnit = input.CustomerInfo.EmptyUnit ?? 0;
            WaterInstallationDateJalali = input.CustomerInfo.WaterInstallationDateJalali;
            SewageInstallationDateJalali = input.CustomerInfo.SewageInstallationDateJalali;
            //WaterCount = input.CustomerInfo.WaterCount;
            SewageCalcState = input.CustomerInfo.SewageCalcState ?? 0;
            ContractualCapacity = input.CustomerInfo.ContractualCapacity ?? 0;           
            HouseholdDate = input.CustomerInfo.HouseholdDate;
            if (tmpHouseholdNumber > 0 &&
               isHouseholdDateCorrect &&
               householdDateTmp.Value.AddYears(1) >= (householdReferenceDate ?? DateOnly.FromDateTime(DateAndTime.Now)))
            {
                HouseholdNumber = tmpHouseholdNumber;
            }
            else
            {
                HouseholdNumber = 0;
                tmpHouseholdNumber = 0;
            }
            //HouseholdNumber = tmpHouseholdNumber;
            ReadingNumber = input.CustomerInfo.ReadingNumber ?? string.Empty;
            VillageId = input.CustomerInfo.VillageId;
            IsSpecial = input.CustomerInfo.IsSpecial;
            BillId = input.MeterPreviousData.BillId ?? string.Empty;
            VirtualCategoryId = input.CustomerInfo.VirtualCategoryId ?? 0;
            WaterRegisterDate = input.CustomerInfo.WaterRegisterDate;
            SewageRegisterDate = input.CustomerInfo.SewageRegisterDate;
        }
    }
}
