using Aban360.CalculationPool.Domain.Features.Bill.Dtos.Commands;
using Aban360.CalculationPool.Domain.Features.Bill.Dtos.Queries;
using Aban360.CalculationPool.Persistence.Features.Bill.Queries.Contracts;
using Aban360.Common.Db.Dapper;
using Dapper;
using Microsoft.Extensions.Configuration;

namespace Aban360.CalculationPool.Persistence.Features.Bill.Queries.Implementations
{
    public sealed class CollectBillsQueryService : AbstractBaseConnection, ICollectBillsQueryService
    {
        public CollectBillsQueryService(IConfiguration configuration)
            : base(configuration)
        {
        }
        public async Task<IEnumerable<CollectBillsDataDto>> Get(CollectBillsGetDataToSendInputDto input, CancellationToken cancellationToken = default)
        {
            string query = GetQuery();
            using System.Data.IDbConnection connection = _sqlReportConnection;
            IEnumerable<CollectBillsDataDto> data = await connection.QueryAsync<CollectBillsDataDto>(new CommandDefinition(query, new { input.FromDateJalali, input.ToDateJalali }, commandTimeout: 180, cancellationToken: cancellationToken));

            return data;
        }
        private string GetQuery()
        {
            // External positional file contract: keep column order and business eligibility filters unchanged.
            return @"Select
						CONCAT(
							 c.ZoneTitle, ';', --ZoneTitle,
							 '', ';',--ZoneAddress,
							 '122', ';',--EmergencyContactNumber,
							 666 ,' ' Collate Latin1_General_BIN2 ,';',
							 IIF(LEN(TRIM(c.ReadingNumber))>3,SUBSTRING(TRIM(c.ReadingNumber),1,2),'00'), ';',--MadoodeQeraat,
							 REPLACE(SUBSTRING(B.RegisterDay,1,7),'/','-'), ';',--Cycle,
							 N'خوداظهاری', ';',
							 b.RegisterDay, ';', --IssueDate,
							 '', ';',--NextReadingDate,
							 b.OldDbSerial, ';',--BillSerialNumber,
							 c.ReadingNumber, ';',--SubscriptionNumber,
							 c.CustomerNumber, ';',--FileNumber,
							 REPLACE(CONCAT_WS(' ', TRIM(c.FirstName), TRIM(c.SureName)),';',''), ';',--FullName,
							 REPLACE(Trim(c.Address),';',''), ';',--Address,
							 c.PostalCode, ';', --ZipCode, ';',
							 c.MeterSerialBody, ';', --CounterSerialNumber, ';',
							 b.CounterStateTitle, ';', --CounterStatus, ';',
							 c.DomesticCount, ';', --ResidentialPurchased, ';',
							 IIF(c.DomesticCount- c.EmptyCount>0, c.DomesticCount- c.EmptyCount, 0), ';', --ResidentialOccupied, ';',
							 IIF(c.CommercialCount + c.OtherCount>0,c.CommercialCount + c.OtherCount,0), ';', --NonResidentialPurchased, ';',
							 c.FamilyCount, ';', --FamilyCount, ';',
							 c.UsageTitle, ';', --Tariff, ';',
							 c.WaterDiameterTitle	, ';', --WaterDiameter, ';',
							 c.MainSiphonTitle, ';', --SewageDiameter, ';',
							 c.ContractCapacity, ';', --Capacity, ';',
							 b.PreviousDay, ';', --PreviousReadingDate, ';',
							 b.NextDay, ';', --CurrentReadingDate, ';',
							 b.Duration, ';', --Days, ';',
							 b.PreviousNumber, ';', --PreviousCounterDigit, ';',
							 b.NextNumber, ';', --CurrentCounterDigit, ';', 
							 b.Consumption, ';', --Consumption, ';',
							 b.ConsumptionAverage, ';', --AverageConsumption, ';',
							 b.Consumption, ';', --AllowedConsumption, ';', 
							 0, ';', --ExtraConsumption, ';',  
							 b.PreDebt, ';', --PreviousDebt , ';',  
							 b.Item16, ';', --BudgetLawToll, ';',
							 b.Item6, ';', --WaterCostNote2, ';',   b.ab_20
							 b.Item7, ';', --WaterCostNote3, ';', b.TAB_ABN_A
							 b.Item3, ';', --WaterSubscription, ';',
							 b.Item1, ';', --WaterCost, ';',
							 b.Item11, ';', --WarmWaterCost, ';',
							 b.Item12, ';', --ExtraWaterCost, ';',
							 0, ';', --WaterSubscriptionNote3, ';',
							 0, ';', --WaterArticle7, ';',
							 b.Item2, ';', --SewageCost, ';',
							 b.Item4, ';', --SewageSubscription, ';',
							 0, ';', --SewageCostNote3, ';',  b.TAB_ABN_F
							 0, ';', --SewageSubscriptionNote3, ';',
							 0, ';', --SewageArticle7, ';',
							 b.Item5, ';', --ValueAddedTax, ';',
							 0, ';', --WaterBranchInstallmentCost, ';',  b.C200
							 0, ';', --SewageInstallmentCost, ';',
							 0, ';', --ServiceInstallmentCost, ';',
							 0, ';', --WaterInstallmentCost, ';',
							 0, ';', --OtherCostsDescription, ';',
							 0, ';', --OtherCostsAmount, ';',
							 b.Payable, ';', --InvoiceSum, ';', 
							 b.SumItems, ';', 
							 b.Payable, ';', 
							 ' ', ';', --AmountString, ';',
							 b.Deadline, ';', --PaymentDate, ';',
							 ' ', ';', --BillMessage, ';',
							 trim(b.BillId), ';', --BillID, ';',
							 trim(b.PayId), ';', --PaymentID, ';',
							 (RIGHT('0000000000000'+ISNULL( trim(B.BillId),''),13) Collate Latin1_General_BIN2 + RIGHT('0000000000000'+ISNULL(trim(B.PayId),''),13)) Collate Latin1_General_BIN2 , ';', --Barcode,
							 Trim(c.MobileNo),';', --MobileNumber,
						     IIF(LEN(TRIM(c.NationalId)) in (10,11),TRIM(c.NationalId),''),';', --cod meli,
						   	 SUBSTRING(k.StringCode,1,4),';',--tarefe 4 char, karbari
							 IIF(c.ZoneId<140000, 
								IIF(z.StringCode is NULL, '00',SUBSTRING(z.StringCode,1,2)),
								IIF(v.StringCode is NULL, '00',SUBSTRING(v.StringCode,1,2))),';',--ostan provinceCode
							 ''/*IIF(c.ZoneId<140000, 
								IIF(z.StringCode is NULL, '00',SUBSTRING(z.StringCode,3,2)),
								IIF(v.StringCode is NULL, '00',SUBSTRING(v.StringCode,3,2)))*/,';',-- shahrestan
							 ''/*IIF(c.ZoneId<140000, 
								IIF(z.StringCode is NULL, '00',SUBSTRING(z.StringCode,5,2)),
								IIF(v.StringCode is NULL, '00',SUBSTRING(v.StringCode,5,2)))*/,';',-- baxsh
							 ''/*IIF(c.ZoneId<140000, 
								 IIF(z.StringCode is NULL, '0000',SUBSTRING(z.StringCode,7,4)),
								 IIF(v.StringCode is NULL, '0000',SUBSTRING(v.StringCode,7,4)))*/,';',-- shahr - dehestan
							 ''/*IIF(c.ZoneId<140000, 
								  '000000',
								  IIF(v.StringCode is NULL, '000000', SUBSTRING(v.StringCode,11,6)))*/,';',-- abadi roosta

							 --IIF(tg.StringCode is null,'000',tg.StringCode),';', -- new: 3 char coding dastgah ejraii parent
							 --IIF(t.StringCode is null,'0000',t.StringCode),';',	 -- new: 4 char coding dastah ejraii child
						
							 IIF(c.ZoneId>140000,1,2),';',-- shahr ya roosta
							 2,';',--movaqat daem 75 BranchTypeCode
							 IIF(c.UsageId in (1,3), c.UsageId ,2),';', --CalculationTypeCode
							 IIF(c.SewageRegisterDateJalali>'1330/01/01',3,1),';',--ServiceTypeCode
							 1,';',--BranchStatusCode 1:daier
							 IIF(b.CounterStateCode in (4,7,8),2,1),';', --ReadingStatusCode
							 1,';', --BillStatusCode
							 1,';',--ReadingTypeCode   
							 IIF(b.CounterStateCode in (1),2,1),';',--CounterStatusCode
							 IIF(b.CounterStateCode in (8),2,1),';',--BillKindCode
							 1,';',-- CityCoefficient
							 b.DomesticCount+b.CommercialCount+b.OtherCount,';',--CalcUnits
							 b.ContractCapacity,';', --SewageCapacity
							 b.Item10,';',--javani YouthPopulation - zarib_d
							 '',';',--Reserve1
							 '',';',--Reserve2
							 '',';',--Reserve3
							 0,';',--Reserve4
							 0,';',--Reserve5
							 0,';',--Reserve6 
							   IIF(c.ZoneId<140000,z.StringCode,v.StringCode)+
							   SUBSTRING(k.StringCode,1,4)+--tarefe 4 char, karbari
							   IIF(tg.StringCode is null,'000',tg.StringCode)+ -- new: 3 char coding dastgah ejraii parent
							   IIF(t.StringCode is null,'0000',t.StringCode)	 -- new: 4 char coding dastah ejraii child
							 )AS 'Row'
					From CustomerWarehouse.dbo.Clients c
					Join CustomerWarehouse.dbo.Bills b
						On c.ZoneId=b.ZoneId AND c.CustomerNumber=b.CustomerNumber
					Join [Db70].dbo.T41 k
						On c.UsageId=k.C0
					Join Db70.dbo.T51 z
						On c.ZoneId=z.C0
					LEFT JOIN Db70.dbo.Village v
						On c.ZoneId=v.ZoneId and c.VillageId=v.VillageId
					OUTER APPLY
						(
							Select TOP (1) bt.Id, bt.TagId, bt.BillId, bt.ExpireDateJalali
							From CustomerWarehouse.dbo.BillIdTags bt
							Where TRIM(bt.BillId)= TRIM(b.BillId) COLLATE SQL_Latin1_General_CP1_CI_AS
							Order by bt.CreateDateTime Asc, bt.Id Asc
						)as bt
					LEFT JOIN  CustomerWarehouse.dbo.Tags t
						On t.Id=bt.TagId
					LEFT JOIN CustomerWarehouse.dbo.TagGroups tg
						On t.TagGroupId=tg.Id and tg.MainTagGroupId=11
					Where 
						b.NextNumber>=b.PreviousNumber AND --tmp
						SUBSTRING(z.StringCode,1,2)='10' AND --tmp
						LEN(   IIF(c.ZoneId<140000,z.StringCode,v.StringCode)+ --tmp
							   SUBSTRING(k.StringCode,1,4)+--tarefe 4 char, karbari
							   IIF(tg.StringCode is null,'000',tg.StringCode)+ -- new: 3 char coding dastgah ejraii parent
							   IIF(t.StringCode is null,'0000',t.StringCode))=27 AND
						c.ToDayJalali IS NULL AND
						b.CounterStateCode NOT IN (4,7,8) AND
						b.RegisterDay BETWEEN @FromDateJalali AND @ToDateJalali AND
						EXISTS (SELECT 1 FROM CounterReadingTest01.dbo.CounterState cs
                                WHERE cs.MoshtarakinId = b.CounterStateCode AND cs.ZoneId = b.ZoneId AND cs.IsActive = 1) AND
						TRIM(b.BillId)<>'' AND
						TRIM(b.PayId)<>'' AND 
						b.Payable>10000 AND 
						LEN(TRIM(c.MobileNo))=11 AND
						b.Deadline>'1400/01/01' AND
						( bt.BillId IS NULL OR
						 (LEN(TRIM(bt.ExpireDateJalali))=0) OR
						 LEN(TRIM(bt.ExpireDateJalali))=10 AND AbAndFazelab.dbo.PersianToMiladi(ExpireDateJalali) > AbAndFazelab.dbo.PersianToMiladi(b.RegisterDay))";
        }
    }
}
