using Aban360.Common.BaseEntities;
using Aban360.Common.Db.Dapper;
using Aban360.Common.Exceptions;
using Aban360.Common.Literals;
using Aban360.ReportPool.Domain.Base;
using Aban360.ReportPool.Domain.Features.ConsumersInfo.Dto;
using Dapper;
using DNTPersianUtils.Core;
using Microsoft.Extensions.Configuration;

namespace Aban360.ReportPool.Persistence.Features.ConsumersInfo.Contracts
{
    internal sealed class CustomerGeneralInfoQueryService : AbstractBaseConnection, ICustomerGeneralInfoQueryService
    {
        public CustomerGeneralInfoQueryService(IConfiguration configuration)
            : base(configuration)
        {
        }

        public async Task<ReportOutput<CustomerGeneralInfoHeaderDto, CustomerGeneralInfoDataDto>> Get(ZoneIdAndCustomerNumber input)
        {
            string dbName = GetDbName(input.ZoneId);
            string query = GetPersonalQuery();
            CustomerGeneralInfoDto customerInfo = await _sqlReportConnection.QueryFirstOrDefaultAsync<CustomerGeneralInfoDto>(query, input);
            if (customerInfo == null)
            {
                throw new InvalidBillIdException(ExceptionLiterals.CustomerNotFound);
            }

            CustomerGeneralInfoDataDto data_v1 = GetData(customerInfo);
            CustomerGeneralInfoHeaderDto header = GetHeader(customerInfo);

            CustomerGeneralInfoDataDto data_v2 = await GetBillInfo(data_v1, input, dbName);
            CustomerGeneralInfoDataDto data_v3 = await GetPaymentInfo(data_v2, input, dbName);
            IEnumerable<CustomerGeneralInfoDataDto> data_v4 = [await GetMeterChangeInfo(data_v3, input, dbName)];

            ReportOutput<CustomerGeneralInfoHeaderDto, CustomerGeneralInfoDataDto> result = new(ReportLiterals.CustomerGeneralInfo, header, data_v4);

            return result;
        }
        private async Task<CustomerGeneralInfoDataDto> GetBillInfo(CustomerGeneralInfoDataDto customerInfo, ZoneIdAndCustomerNumber input, string dbName)
        {
            string query = GetBillInfo(dbName);
            CustomerGeneralBillInfoDto billInfo = await _sqlReportConnection.QueryFirstOrDefaultAsync<CustomerGeneralBillInfoDto>(query, input);
            /*if (billInfo == null)
            {
                throw new InvalidBillIdException(ExceptionLiterals.BillIdNotFound);
            }*/
            customerInfo.CounterStateCode = billInfo == null ? "0" : billInfo.CounterStateCode;
            customerInfo.LatestMeterNumber = billInfo == null ? 0 : billInfo.LatestMeterNumber;
            customerInfo.LatestMeterReading = billInfo == null ? "0" : billInfo.LatestMeterReading;
            customerInfo.UsageStatusTitle = billInfo == null ? string.Empty : billInfo.UsageStatusTitle;
            customerInfo.CounterStateTitle = billInfo == null ? string.Empty : billInfo.CounterStateTitle;
            customerInfo.PaymentId = billInfo == null ? string.Empty : billInfo.PaymentId;

            return customerInfo;
        }
        private async Task<CustomerGeneralInfoDataDto> GetMeterChangeInfo(CustomerGeneralInfoDataDto customerInfo, ZoneIdAndCustomerNumber input, string dbName)
        {
            string query = GetMeterChangeInfo(dbName);
            CustomerGeneralMeterChangeInfoDto? latestMeterChange = await _sqlReportConnection.QueryFirstOrDefaultAsync<CustomerGeneralMeterChangeInfoDto>(query, input);
            customerInfo.MeterChangeDateJalali = latestMeterChange?.MeterChangeDateJalali;

            return customerInfo;
        }
        private async Task<CustomerGeneralInfoDataDto> GetPaymentInfo(CustomerGeneralInfoDataDto customerInfo, ZoneIdAndCustomerNumber input, string dbName)
        {
            string query = GetPaymentInfo(dbName);
            CustomerGeneralPaymentInfoDto latestMeterChange = await _sqlReportConnection.QueryFirstOrDefaultAsync<CustomerGeneralPaymentInfoDto>(query, input);
            customerInfo.LatestPaymentDateJalali = latestMeterChange == null ? string.Empty : latestMeterChange.LatestPaymentDateJalali;

            return customerInfo;
        }

        private CustomerGeneralInfoDataDto GetData(CustomerGeneralInfoDto input)
        {
            return new CustomerGeneralInfoDataDto()
            {
                CustomerNumber = input.CustomerNumber,
                RegionTitle = input.RegionTitle,
                ZoneTitle = input.ZoneTitle,
                ZoneId=input.ZoneId,
                PostalCode = input.PostalCode,
                N = input.N,
                E = input.E,
                Address = input.Address,

                TotalUnit = input.TotalUnit,
                CommercialUnit = input.CommercialUnit,
                DomesticUnit = input.DomesticUnit,
                OtherUnit = input.OtherUnit,
                EmptyUnit = input.EmptyUnit,
                HouseholdNumber = input.HouseholdNumber,

                WaterDebtAmount = input.WaterDebtAmount,
                SewageDebtAmount = input.SewageDebtAmount,
                LatestPaymentDateJalali = input.LatestPaymentDateJalali,

                CounterStateCode = input.CounterStateCode,
                LatestMeterNumber = input.LatestMeterNumber,
                MeterLife = input.MeterLife,
                BodySerial = input.BodySerial,
                MeterChangeDateJalali = input.MeterChangeDateJalali,
                LatestMeterReading = input.LatestMeterReading,
                UsageStatusTitle = input.UsageStatusTitle,
                CommonSiphon = input.CommonSiphon,
                DeletionStateTitle = input.DeletionStateTitle,
                DeletionStateId= input.DeletionStateId,

            };
        }
        private CustomerGeneralInfoHeaderDto GetHeader(CustomerGeneralInfoDto input)
        {
            return new CustomerGeneralInfoHeaderDto()
            {
                CustomerNumber=input.CustomerNumber,
                FirstName = input.FirstName,
                Surname = input.Surname,
                FullName = input.FullName,
                FatherName = input.FatherName,
                NationalCode = input.NationalCode,
                MobileNumber = input.MobileNumber,
                ReadingNumber = input.ReadingNumber,
                BillId = input.BillId,
                UsageTitle = input.UsageTitle,
                UsageId = input.UsageId,
                UsageConsumptionId = input.UsageConsumptionId,
                UsageConsumptionTitle = input.UsageConsumptionTitle,
                ContractualCapacity = input.ContractualCapacity,
                MeterDiameterId = input.MeterDiameterId,
                MeterDiameterTitle = input.MeterDiameterTitle,
                MainSiphon = input.MainSiphon,
                BranchTypeTitle = input.BranchTypeTitle,
                DiscountType = input.DiscountType,
                WaterRequestDateJalali = input.WaterRequestDateJalali,
                WaterInstallationDateJalali = input.WaterInstallationDateJalali,
                SewageRequestDateJalali = input.SewageRequestDateJalali,
                SewageInstallationDateJalali = input.SewageInstallationDateJalali,
                DeletionStateTitle = input.DeletionStateTitle,
                ReportDateJalali = DateTime.Now.ToShortPersianDateString(),
                Title = ReportLiterals.CustomerGeneralInfo,
            };
        }

        private string GetPersonalQuery()
        {
            return @"SELECT TOP 1
                        c.CustomerNumber,
                        c.ZoneId,
                        TRIM(c.FirstName) AS FirstName,
                        TRIM(c.SureName) AS Surname,
                        TRIM(c.FirstName) + ' ' + TRIM(c.SureName) AS FullName,
                        TRIM(c.FatherName) AS FatherName,
                        TRIM(c.NationalId) AS NationalCode,
                        TRIM(c.MobileNo) AS MobileNumber,
                        TRIM(c.ReadingNumber) AS ReadingNumber,
                        c.BillId,
                        c.UsageTitle,
                        c.UsageId,
                        c.UsageId2 AS UsageConsumptionId,
                        IIF(c.UsageId2 = 0, c.UsageTitle, c.UsageTitle2) AS UsageConsumptionTitle,
                        c.ContractCapacity AS ContractualCapacity,
                        c.WaterDiameterId AS MeterDiameterId,
                        c.WaterDiameterTitle AS MeterDiameterTitle,
                        c.MainSiphonTitle AS MainSiphon,
                        c.BranchType AS BranchTypeTitle,
                        c.DeletionStateTitle,
                        c.DeletionStateId,
                        0 AS DiscountType,
                        c.WaterRequestDate AS WaterRequestDateJalali,
                        c.PhysicalWaterInstallDateJalali AS WaterInstallationDateJalali,
                        c.SewageRequestDate AS SewageRequestDateJalali,
                        c.PhysicalSewageInstallDateJalali AS SewageInstallationDateJalali,

                        t46.C2 AS RegionTitle,
                        c.ZoneTitle,
                        TRIM(c.PostalCode) AS PostalCode,
                        TRIM(c.Address) AS Address,

                        c.DomesticCount + c.CommercialCount + c.OtherCount AS TotalUnit,
                        c.DomesticCount AS DomesticUnit,
                        c.CommercialCount AS CommercialUnit,
                        c.OtherCount AS OtherUnit,
                        c.EmptyCount AS EmptyUnit,
                        c.FamilyCount AS HouseholdNumber,

                        TRIM(c.MeterSerialBody) AS BodySerial,
                        c.HasCommonSiphon AS CommonSiphon,
                        CAST(IIF(wb.id IS NULL, 0, wb.Debt) AS bigint) AS WaterDebtAmount
                    FROM [CustomerWarehouse].dbo.Clients c
                    LEFT JOIN [Db70].dbo.T51 t51 ON c.ZoneId = t51.C0
                    LEFT JOIN [Db70].dbo.t46 t46 ON t51.C1 = t46.C0
                    LEFT JOIN CustomerWarehouse.dbo.WaterDebt wb ON c.BillId COLLATE SQL_Latin1_General_CP1_CI_AS = wb.BillId COLLATE SQL_Latin1_General_CP1_CI_AS
                    WHERE c.ZoneId = @zoneId
                      AND c.CustomerNumber = @customerNumber
                      AND c.ToDayJalali IS NULL";
        }
        private string GetBillInfo(string dbName)
        {
            return @$"Select Top 1
						b.cod_vas as CounterStateCode,
						v.Title as CounterStateTitle,
						b.today_no as LatestMeterNumber,
						b.today_date as LatestMeterReading,
						'-' as UsageStatusTitle,
						TRIM(b.sh_pard1) PaymentId
					From [{dbName}].dbo.bed_bes b
					Join Db70.dbo.CounterVaziat v
						ON b.cod_vas=v.MoshtarakinId
					Where 
						b.town=@zoneId AND
						b.radif=@customerNumber
					Order by b.date_bed DESC";
        }
        private string GetMeterChangeInfo(string dbName)
        {
            return $@"Select Top 1
						t.taviz_date as MeterChangeDateJalali
					From [{dbName}].dbo.taviz	t
					Where 
						t.town=@zoneId AND
						t.radif=@customerNumber
					Order by t.date_sabt DESC";
        }
        private string GetPaymentInfo(string dbName)
        {
            return @$"Select Top 1
                    	date_sabt as LatestPaymentDateJalali
                    From [{dbName}].dbo.vosolab
                    Where 
						town=@zoneId AND
						radif=@customerNumber
                    Order By date_sabt DESC";
        }
    }
}
