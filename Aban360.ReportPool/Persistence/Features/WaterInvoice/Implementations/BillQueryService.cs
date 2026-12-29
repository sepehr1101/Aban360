using Aban360.Common.Db.Dapper;
using Aban360.Common.Exceptions;
using Aban360.Common.Literals;
using Aban360.ReportPool.Domain.Features.InvoiceInfo.Dto;
using Aban360.ReportPool.Persistence.Features.WaterInvoice.Contracts;
using Dapper;
using Microsoft.Extensions.Configuration;

namespace Aban360.ReportPool.Persistence.Features.WaterInvoice.Implementations
{
    internal sealed class BillQueryService : AbstractBaseConnection, IBillQueryService
    {
        private int _latestListRecordMax = 500;
        public BillQueryService(IConfiguration configuration)
            : base(configuration)
        {
        }

        public async Task<BillItemsGetDto> Get(int id)
        {
            string query = GetItemsByBillIdQuery();
            BillItemsGetDto? data = await _sqlReportConnection.QueryFirstOrDefaultAsync<BillItemsGetDto>(query, new { id });
            if (data == null)
            {
                throw new InvalidBillIdException(ExceptionLiterals.InvoiceNotFound);
            }
            return data;
        }
        public async Task<IEnumerable<BillTransactionDetailGetDto>> GetBillDetails(string billId)
        {
            string query = GetPreviousBillsDetailsQuery();
            IEnumerable<BillTransactionDetailGetDto> result = await _sqlReportConnection.QueryAsync<BillTransactionDetailGetDto>(query, new { billId });
            return result;
        }
        public async Task<IEnumerable<BillHistoryDataOutputDto>> GetHistory(BillHistoryInputDto inputDto)
        {
            string query = GetBillHistoryQuery();
            IEnumerable<BillHistoryDataOutputDto> result = await _sqlReportConnection.QueryAsync<BillHistoryDataOutputDto>(query, inputDto);
            return result;
        }
        public async Task<IEnumerable<BillLatestListDataOutputDto>> GetLatestList(BillLatestListInputDto inputDto)
        {
            string query = GetBillLatestListQuery();
            IEnumerable<BillLatestListDataOutputDto> result = await _sqlReportConnection.QueryAsync<BillLatestListDataOutputDto>(query, inputDto, null, 180);
            return result;
        }
        public async Task<IEnumerable<BillLatestListDataOutputDto>> GetLatestListByBedBes(BillLatestListInputDto inputDto)
        {
            string dbName = GetDbName(inputDto.ZoneId);
            string query = GetBedBesLatestListQuery(dbName);
            IEnumerable<BillLatestListDataOutputDto> result = await _sqlReportConnection.QueryAsync<BillLatestListDataOutputDto>(query, inputDto, null, 180);
            return result;
        }
        public async Task<IEnumerable<MeterReadingExcelFileDownloadDateOutputDto>> GetLatestListForExcel(BillLatestListInputDto inputDto)
        {
            string dbName = GetDbName(inputDto.ZoneId);
            string query = GetBedBesLatestListExcelQuery(dbName);
            IEnumerable<MeterReadingExcelFileDownloadDateOutputDto> result = await _sqlReportConnection.QueryAsync<MeterReadingExcelFileDownloadDateOutputDto>(query, inputDto, null, 180);
            return result;
        }
        public async Task<IEnumerable<BillLatestListDataOutputDto>> GetLatestForNonRead(BillLatestListInputDto inputDto, string dateJalali)
        {
            string dbName = GetDbName(inputDto.ZoneId);
            string query = GetBedBesLatestForNonReadQuery(dbName);
            IEnumerable<BillLatestListDataOutputDto> result = await _sqlReportConnection.QueryAsync<BillLatestListDataOutputDto>(query, new { inputDto.ZoneId, inputDto.FromReadingNumber, inputDto.ToReadingNumber, dateJalali }, null, 180);
            return result;
        }
        public async Task<IEnumerable<BillsOldDbDelUpdateDto>> GetReturnedId(BillFindReturnedInputDto inputDto)
        {
            string query = GetBillsIdReturnedQuery();
            IEnumerable<BillsOldDbDelUpdateDto> result = await _sqlReportConnection.QueryAsync<BillsOldDbDelUpdateDto>(query, inputDto);

            return result;
        }
        public async Task<BillsOldDbDelUpdateDto> GetReturnedBill(BillFindReturnedInputDto inputDto, string type)
        {
            string query = GetRepairReturnedQuery(Convert.ToInt32(type));
            IEnumerable<BillsOldDbDelUpdateDto> result = await _sqlReportConnection.QueryAsync<BillsOldDbDelUpdateDto>(query, inputDto);
			if ((result?.Count() ?? 0) != 1)
			{
                throw new InvalidBillIdException(ExceptionLiterals.NotFoundRepairInBills);
            }
			return result.FirstOrDefault() ;
        }

        private string GetItemsByBillIdQuery()
        {
            return $@"Select 
						Id,
						BillId,
						CustomerNumber,
						t46.C0 RegionId,
						t46.C2 RegionTitle,
						ZoneId,
						ZoneTitle,
						UsageId,
						UsageTitle,
						BranchTypeId,
						BranchType BranchTypeTitle,
						PreviousDay PreviousDateJalali,
						NextDay CurrentDateJalali,
						PreviousNumber PreviousNumber,
						NextNumber CurrentNumber,
						Duration,
						Consumption	,
						ConsumptionAverage,
						Item1 AbBaha,
						Item2 FazelabBaha,
						Item3 AbonmanAb,
						Item4 AbonmanFazelab,
						Item5 Maliat,
						Item6 Tabsare2,
						Item7 Tabsare2_3,
						Item8 Jarime,
						Item9 Abresani,
						Item10  JavaniJamiat,
						Item11 FaslGarm,
						Item12 ZaribTadil,
						Item13 Tabsare3Ab,
						Item14 Tabsare3Fazelab,
						Item15 TabsareAbonmanFazelab,
						Item16 GhanonBoodje,
						Item17 JavazemKahande,
						Item18 AvarezSanati,
						ISNULL(ItemOff1, 0) AbBahaDiscount,
						ISNULL(ItemOff2, 0) FazelabBahaDiscount,
						ISNULL(ItemOff3, 0) AbonmanAbDiscount,
						ISNULL(ItemOff4, 0) AbonmanFazelabDiscount,
						ISNULL(ItemOff5, 0) MaliatDiscount,
						ISNULL(ItemOff6, 0) Tabsare2Discount,
						ISNULL(ItemOff7, 0) Tabsare2_3Discount,
						ISNULL(ItemOff8, 0) JarimeDiscount,
						ISNULL(ItemOff9, 0) AbresaniDiscount,
						ISNULL(ItemOff10, 0) JavaniJamiatDiscount,
						ISNULL(ItemOff11, 0) FaslGarmDiscount,
						ISNULL(ItemOff12, 0) ZaribTadilDiscount,
						ISNULL(ItemOff13, 0) Tabsare3AbDiscount,
						ISNULL(ItemOff14, 0) Tabsare3FazelabDiscount,
						ISNULL(ItemOff15, 0) TabsareAbonmanFazelabDiscount,
						ISNULL(ItemOff16, 0) GhanonBoodjeDiscount,
						ISNULL(ItemOff17, 0) JavazemKahandeDiscount,
						ISNULL(ItemOff18, 0) AvarezSanatiDiscount
					From CustomerWarehouse.dbo.Bills
					Left Join [Db70].dbo.T51 t51
						On ZoneId=t51.C0
					Left Join [Db70].dbo.T46 t46
						On t51.C1=t46.C0
					Where Id=@id";
        }
        private string GetPreviousBillsDetailsQuery()
        {
            return $@"Select 
						b.ZoneId,
						b.ZoneTitle,
						b.CustomerNumber,
						b.BillId,
						b.UsageId UsageSellId,
						b.UsageTitle UsageSellTitle,
						b.UsageId2 UsageConsumptionId,
						b.UsageTitle2 UsageConsumptionTitle,
						b.BranchTypeId,
						b.BranchType BranchTypeTitle,
						b.PreviousDay PreviousDateJalali,
						b.PreviousNumber,
						b.NextDay CurrentDateJalali,
						b.NextNumber,
						b.Consumption,
						b.ConsumptionAverage,
						b.SumItems,
						b.DomesticCount DomesticUnit,
						b.CommercialCount CommercialUnit,
						b.OtherCount OtherUnit,
						b.EmptyCount,
						b.CounterStateCode,
						b.CounterStateTitle,
						b.RegisterDay RegisterDateJalali
					From [CustomerWarehouse].dbo.Bills b
					Where 
						BillId=@BillId AND
						CustomerWarehouse.dbo.PersianToMiladi(RegisterDay)>=DATEADD(YEAR,-1,GETDATE())
					Order by RegisterDay ASC";
        }
        private string GetBillHistoryQuery()
        {
            return $@"Select 
						Id,
						BillId,
						CustomerNumber,
						t46.C0 RegionId,
						t46.C2 RegionTitle,
						ZoneId,
						ZoneTitle,
						UsageId,
						UsageTitle,
						BranchTypeId,
						BranchType BranchTypeTitle,
						Consumption	,
						ConsumptionAverage,
						Item1 AbBaha,
						Item2 FazelabBaha,
						Item3 AbonmanAb,
						Item4 AbonmanFazelab,
						Item5 Maliat,
						Item6 Tabsare2,
						Item7 Tabsare2_3,
						Item8 Jarime,
						Item9 Abresani,
						Item10  JavaniJamiat,
						Item11 FaslGarm,
						Item12 ZaribTadil,
						Item13 Tabsare3Ab,
						Item14 Tabsare3Fazelab,
						Item15 TabsareAbonmanFazelab,
						Item16 GhanonBoodje,
						Item17 JavazemKahande,
						Item18 AvarezSanati,
						Payable,
						SumItems
					From CustomerWarehouse.dbo.Bills
					Left Join [Db70].dbo.T51 t51
						On ZoneId=t51.C0
					Left Join [Db70].dbo.T46 t46
						On t51.C1=t46.C0
					Where 
						BillId=@BillId AND
						RegisterDay BETWEEN @FromDateJalali AND @ToDateJalali AND
					    CounterStateCode NOT IN (4,7)
					Order by RegisterDay ASC";
        }
        private string GetBillLatestListQuery()
        {
            return $@";With Cte As(
						Select 
							b.Id,
							b.BillId,
							b.CustomerNumber,
							b.ReadingNumber,
							t46.C0 RegionId,
							t46.C2 RegionTitle,
							b.ZoneId,
							b.ZoneTitle,
							b.UsageId,
							b.UsageTitle,
							b.BranchTypeId,
							b.BranchType BranchTypeTitle,
							b.Consumption ,
							b.ConsumptionAverage,
							b.CounterStateCode,
							b.CounterStateTitle,
							b.RegisterDay RegisterDateJalali,
							Rn=ROW_NUMBER() OVER(PARTITION BY b.BillId ORDER BY b.RegisterDay DESC)
					From CustomerWarehouse.dbo.Clients c
				    Join CustomerWarehouse.dbo.Bills b
						On c.ZoneId=b.ZoneId AND c.CustomerNumber=b.CustomerNumber
					Left Join [Db70].dbo.T51 t51
						On b.ZoneId=t51.C0
					Left Join [Db70].dbo.T46 t46
						On t51.C1=t46.C0
					Where 
						c.ToDayJalali IS NULL AND
						c.DeletionStateId NOT IN (1,5) AND
						c.ZoneId=@ZoneId AND
						c.ReadingNumber  BETWEEN @FromReadingNumber AND @ToReadingNumber
					)
					Select Top {_latestListRecordMax} * 
					From Cte
					Where 
						Rn=1 AND
						CustomerWarehouse.dbo.PersianToMiladi(RegisterDateJalali)<DATEADD(DAY,-15,Cast(GETDATE() AS date))";
        }
        private string GetBedBesLatestListQuery(string dbName)
        {
            return $@";WITH CTE AS(
						Select 
							b.Id,
							b.sh_ghabs1 BillId,
							b.radif CustomerNumber,
							b.eshtrak ReadingNumber,
							t46.C0 RegionId,
							t46.C2 RegionTitle,
							b.town ZoneId,
							t51.C2 ZoneTitle,
							b.cod_enshab UsageId,
							t41.C1 UsageTitle,
							b.noe_va BranchTypeId,
							t7.C1 BranchTypeTitle,
							b.today_no PreviousNumber,
							b.today_date PreviousDateJalali,
							b.masraf Consumption ,
							b.rate ConsumptionAverage,
							b.cod_vas CounterStateCode,
							cv.Title CounterStateTitle,
							b.date_bed RegisterDateJalali,
							b.del IsReturned,
							Rn=ROW_NUMBER() OVER(PARTITION BY b.town,b.radif ORDER BY b.date_bed DESC)
						From [{dbName}].dbo.members m 
						Join [{dbName}].dbo.bed_bes b
							ON m.town=b.town AND m.radif=b.radif
						Left Join [Db70].dbo.T51 t51
							On b.town=t51.C0
						Left Join [Db70].dbo.T46 t46
							On t51.C1=t46.C0
						Left Join [Db70].dbo.T41 t41
							On b.cod_enshab=t41.C0
						Left Join [Db70].dbo.T7 t7
							On b.noe_va=t7.C0
						Left Join [Db70].dbo.CounterVaziat cv
							On b.cod_vas=cv.MoshtarakinId
						Where 
							m.hasf NOT IN (1,5) AND
							m.town=@ZoneId AND
							m.eshtrak BETWEEN @FromReadingNumber AND @ToReadingNumber
					)
					Select TOP {_latestListRecordMax} * 
					From CTE
					WHERE
						rn=1 AND
						CustomerWarehouse.dbo.PersianToMiladi(RegisterDateJalali)<DATEADD(DAY,-15,Cast(GETDATE() AS date))";
        }
        private string GetBedBesLatestListExcelQuery(string dbName)
        {
            return $@";WITH CTE AS(
						Select 
							b.town ZoneId,
							t51.C2 ZoneTitle,
							b.radif CustomerNumber,
							b.sh_ghabs1 BillId,
							b.eshtrak ReadingNumber,
							b.today_no PreviousNumber,
							b.today_date PreviousDateJalali,
							b.cod_vas PreviousCounterStateCode,
							b.date_bed PreviousRegisterDateJalali,
							TRIM(m.name)+' '+TRIM(m.family) FullName,
							t46.C0 RegionId,
							t46.C2 RegionTitle,
							b.cod_enshab UsageId,
							t41.C1 UsageTitle,
							b.noe_va BranchTypeId,
							t7.C1 BranchTypeTitle,
							Rn=ROW_NUMBER() OVER(PARTITION BY b.town,b.radif ORDER BY b.date_bed DESC)
						From [{dbName}].dbo.members m 
						Join [{dbName}].dbo.bed_bes b
							ON m.town=b.town AND m.radif=b.radif
						Left Join [Db70].dbo.T51 t51
							On b.town=t51.C0
						Left Join [Db70].dbo.T46 t46
							On t51.C1=t46.C0
						Left Join [Db70].dbo.T41 t41
							On b.cod_enshab=t41.C0
						Left Join [Db70].dbo.T7 t7
							On b.noe_va=t7.C0
						Where 
							m.hasf NOT IN (1,2,5) AND
							m.town=@ZoneId AND
							m.eshtrak BETWEEN @FromReadingNumber AND @ToReadingNumber
					)
					Select TOP {_latestListRecordMax} 
						*,
						0 CurrentCounterStateCode,
						0 AgentCode
					From CTE
					WHERE
						rn=1 AND
						CustomerWarehouse.dbo.PersianToMiladi(PreviousRegisterDateJalali)<DATEADD(DAY,-15,Cast(GETDATE() AS date))";
        }
        private string GetMultizoneExcelQuery()
        {
            return $@"use customerWarehouse
						select 
						b.CustomerNumber,
						b.NextDay,
						b.CounterStateCode,
						666,
						b.ZoneId,
						b.ZoneTitle,
						b.CustomerNumber,
						b.BillId,
						b.ReadingNumber,
						PreviousNumber,
						PreviousDay PreviousDateJalali,
						0 PreviousCounterStateCode,
						RegisterDay PreviousRegisterDateJalali,
						TRIM(m.FirstName)+' '+TRIM(m.SureName) FullName,
						b.ZoneId RegionId,
						b.ZoneTitle RegionTitle,
						b.UsageId UsageId,
						b.UsageTitle UsageTitle,
						b.BranchTypeId,
						b.BranchType BranchTypeTitle,
						b.CounterStateCode

						from Bills b join Clients m
						on b.BillId=m.BillId and m.ToDayJalali is null
						where registerDay>='1405/05/01' and branchTypeId=4 and 
						Consumption=0 and Item1=0 and CounterStateCode in (0,6)";
        }
        private string GetBedBesLatestForNonReadQuery(string dbName)
        {
            return $@";WITH CTE AS(
						Select 
							b.Id,
							b.sh_ghabs1 BillId,
							b.radif CustomerNumber,
							b.eshtrak ReadingNumber,
							t46.C0 RegionId,
							t46.C2 RegionTitle,
							b.town ZoneId,
							t51.C2 ZoneTitle,
							b.cod_enshab UsageId,
							t41.C1 UsageTitle,
							b.noe_va BranchTypeId,
							t7.C1 BranchTypeTitle,
							b.today_no PreviousNumber,
							b.today_date PreviousDateJalali,
							b.masraf Consumption ,
							b.rate ConsumptionAverage,
							b.cod_vas CounterStateCode,
							cv.Title CounterStateTitle,
							b.date_bed RegisterDateJalali,
							b.baha PreviousSumItems,
							b.del IsReturned,
							Rn=ROW_NUMBER() OVER(PARTITION BY b.town,b.radif ORDER BY b.date_bed DESC)
						From [{dbName}].dbo.members m 
						Join [{dbName}].dbo.bed_bes b
							ON m.town=b.town AND m.radif=b.radif
						Left Join [Db70].dbo.T51 t51
							On b.town=t51.C0
						Left Join [Db70].dbo.T46 t46
							On t51.C1=t46.C0
						Left Join [Db70].dbo.T41 t41
							On b.cod_enshab=t41.C0
						Left Join [Db70].dbo.T7 t7
							On b.noe_va=t7.C0
						Left Join [Db70].dbo.CounterVaziat cv
							On b.cod_vas=cv.MoshtarakinId
						Where 
							m.hasf NOT IN (1,2,5) AND
							m.town=@ZoneId AND
							m.eshtrak BETWEEN @FromReadingNumber AND @ToReadingNumber AND
							b.del=0 AND
							b.cod_vas NOT IN (4,7,8)
					)
					Select TOP {_latestListRecordMax} * 
					From CTE
					WHERE
						rn=1 AND
						RegisterDateJalali<@dateJalali";
        }
        private string GetBillsIdReturnedQuery()
        {
            return $@"Select 
						Id ,
						ZoneId ,
						CustomerNumber,
						TypeCode,
						OldDbDel
					From CustomerWarehouse.dbo.Bills
					Where 
						ZoneId = @ZoneId AND
						CustomerNumber = @CustomerNumber AND
						PreviousNumber >= @PreviousNumber AND
						NextNumber  <= @CurrentNumber AND
						PreviousDay >= @PreviousDateJalali AND
						NextDay <= @CurrentDateJalali AND
						--OldDbDel <> 1 AND
						TypeCode IN (1,7,8)  AND
						CounterStateCode NOT IN (4,7,8)";
        }
        private string GetRepairReturnedQuery(int type)
        {
            return $@"Select 
						Id ,
						ZoneId ,
						CustomerNumber,
						TypeCode,
						OldDbDel
					From CustomerWarehouse.dbo.Bills
					Where 
						ZoneId = @ZoneId AND
						CustomerNumber = @CustomerNumber AND
						PreviousNumber >= @PreviousNumber AND
						NextNumber  <= @CurrentNumber AND
						PreviousDay >= @PreviousDateJalali AND
						NextDay <= @CurrentDateJalali AND
						TypeCode = {type}";
        }
    }
}
