using Aban360.Common.BaseEntities;
using Aban360.Common.Exceptions;
using Aban360.Common.Literals;
using Microsoft.Data.SqlClient;
using System.Data;
using Aban360.ReportPool.Domain.Base;
using Aban360.ReportPool.Domain.Features.ConsumersInfo.Dto;
using Aban360.ReportPool.Domain.Features.Transactions;
using Aban360.ReportPool.Persistence.Base;
using Aban360.ReportPool.Persistence.Features.Transactions.Contracts;
using Dapper;
using DNTPersianUtils.Core;
using Microsoft.Extensions.Configuration;

namespace Aban360.ReportPool.Persistence.Features.Transactions.Imlementations
{
    internal sealed class SubscriptionEventQueryService : AbstractBaseConnection, ISubscriptionEventQueryService
    {
        public SubscriptionEventQueryService(IConfiguration configuration)
            : base(configuration)
        {
        }
        public async Task<ReportOutput<WaterEventsSummaryOutputHeaderDto, WaterEventsSummaryOutputDataDto>> GetEventsSummaryDtos(SubscriptionCardexInput input)
        {
            string subscriptionDataQuery = GetSubscriptionEventsDataQuery(input.HasRemovedBills);
            string subscriptionHeaderQuery = GetSubscriptionEventHeaderQuery();
            string waterReplacementInHeaderQuery = GetWaterReplacementDateInHeaderQuery();

            long lastRemained = 0;
            IEnumerable<WaterEventsSummaryOutputDataDto> data = await _sqlReportConnection.QueryAsync<WaterEventsSummaryOutputDataDto>(subscriptionDataQuery, new { billId = input.Input, fromDate = input.FromDateJalali });
            if (data is not null && data.Any())
            {
                data = data.OrderBy(i => i.RegisterDate);

                for (int i = 0; i < data.Count(); i++)
                {
                    WaterEventsSummaryOutputDataDto row = data.ElementAt(i);
                    row.EventDateJalali = row.PayDateJalali == null ? row.CurrentMeterDate : row.PayDateJalali;
                    lastRemained += GetBalanceChange(row);
                    row.Remained = lastRemained;
                }
            }
            WaterEventsSummaryOutputHeaderDto? header = await _sqlReportConnection.QueryFirstOrDefaultAsync<WaterEventsSummaryOutputHeaderDto>(subscriptionHeaderQuery, new { billId = input.Input });
            WaterReplacementInfoOutputDto? replacementInfo = await _sqlReportConnection.QueryFirstOrDefaultAsync<WaterReplacementInfoOutputDto>(waterReplacementInHeaderQuery, new { billId = input.Input, customerNumber = header.CustomerNumber, zoneId = header.ZoneId });
            header.WaterReplacementDate = replacementInfo is not null ? replacementInfo.WaterReplacementDate : string.Empty;
            header.WaterReplacementNumber = replacementInfo is not null ? replacementInfo.WaterReplacementNumber : string.Empty;
            header.Remained = lastRemained;
            header.ReportDateJalali = DateTime.Now.ToShortPersianDateString();
            header.Title = ReportLiterals.SubscriptionEventSummary;

            var result = new ReportOutput<WaterEventsSummaryOutputHeaderDto, WaterEventsSummaryOutputDataDto>(ReportLiterals.SubscriptionEventSummary, header, data);

            return result;
        }
        public async Task<IEnumerable<WaterEventsSummaryOutputDataDto>> GetBillDto(string billId)
        {
            string query = GetSubscriptionEventsDataQuery(true);
            IEnumerable<WaterEventsSummaryOutputDataDto> result = await _sqlReportConnection.QueryAsync<WaterEventsSummaryOutputDataDto>(query, new { billId = billId });
            if (result.Any())
            {
                result = result.OrderBy(i => i.RegisterDate);
            }
            return result;
        }
        public async Task<IEnumerable<WaterEventsSummaryOutputDataDto>> GetBillDto(int zoneId, string registerDate, string fromReadingNumber, string toReadingNumber)
        {
            string query = GetSubscriptionEventsQueryByZoneAndRegisterDay();
            IEnumerable<WaterEventsSummaryOutputDataDto> result = await _sqlReportConnection.QueryAsync<WaterEventsSummaryOutputDataDto>(query, new { zoneId, registerDate, fromReadingNumber, toReadingNumber });
            if (result.Any())
            {
                result = result.OrderBy(i => i.RegisterDate);
            }
            return result;
        }
        public async Task<IEnumerable<WaterEventsSummaryOutputDataDto>> GetBillDto(int zoneId, string fromReadingNumber, string toReadingNumber)
        {
            string query = GetSubscriptionEventsQuerybyZone();
            IEnumerable<WaterEventsSummaryOutputDataDto> result = await _sqlReportConnection.QueryAsync<WaterEventsSummaryOutputDataDto>(query, new { zoneId, fromReadingNumber, toReadingNumber });
            if (result.Any())
            {
                result = result.OrderBy(i => i.RegisterDate);
            }
            return result;
        }
        public async Task<long> ReconcileDebtAsync(string billId, int zoneId, int customerNumber, CancellationToken cancellationToken)
        {
            string dbName = GetDbName(zoneId);
            await using SqlConnection connection = _sqlReportConnection;
            await connection.OpenAsync(cancellationToken);
            await using SqlTransaction transaction = (SqlTransaction)await connection.BeginTransactionAsync(IsolationLevel.ReadUncommitted, cancellationToken);

            CommandDefinition read = new(GetSubscriptionEventsDataQuery(false), new { billId }, transaction, cancellationToken: cancellationToken);
            IEnumerable<WaterEventsSummaryOutputDataDto> rows = await connection.QueryAsync<WaterEventsSummaryOutputDataDto>(read);
            if (!rows.Any())
            {
                throw new InvalidCustomerCommandException("کاردکس مشترک ردیفی برای محاسبه مانده ندارد.");
            }

            long debt = rows.Sum(GetBalanceChange);
            string update = $@"
                UPDATE [{dbName}].dbo.members
                SET bed_bes = @debt
                WHERE town = @zoneId AND radif = @customerNumber AND TRIM(bill_id) = @billId;
                IF @@ROWCOUNT <> 1
                    SELECT 0;
                ELSE
                BEGIN
                    UPDATE CustomerWarehouse.dbo.WaterDebt
                    SET Debt = @debt
                    WHERE TRIM(BillId) = @billId;
                    SELECT @@ROWCOUNT;
                END";
            CommandDefinition write = new(update, new { billId, zoneId, customerNumber, debt }, transaction, cancellationToken: cancellationToken);
            if (await connection.QuerySingleAsync<int>(write) != 1)
            {
                throw new InvalidCustomerCommandException(ExceptionLiterals.InvalidUpdateWaterDebt);
            }

            await transaction.CommitAsync(cancellationToken);
            return debt;
        }

        private static long GetBalanceChange(WaterEventsSummaryOutputDataDto row)
        {
            return row.TypeCode is 7 or 17 ? 0 : row.DebtAmount.Value - row.CreditAmount;
        }

        private string GetSubscriptionEventsDataQuery(bool hasRemovedBills)
        {
            string withoutRemovedBillsQuery = @"
            use CustomerWarehouse
             select
                 TRIM(BillId) BillId ,
	             Id,
	             PreviousNumber PreviousMeterNumber,
	             NextNumber NextMeterNumber, 
	             PreviousDay PreviousMeterDate,
	             NextDay CurrentMeterDate,
               	 Duration,
	             RegisterDay RegisterDate,
	             IIF(SumItems<0, 0, SumItems) DebtAmount,
                 IIF(SumItems<0, SumItems*-1, 0) CreditAmount,
                 IIF(TypeCode=3, N'اصلاحات مثبت' + N' ' + ISNULL(ModifyCauseTitle COLLATE DATABASE_DEFAULT,''),
                     (Case When TypeCode=8 Then v.Title COLLATE DATABASE_DEFAULT Else TypeId COLLATE DATABASE_DEFAULT End)
                     + N' ' + ISNULL(ReturnCauseTitle COLLATE DATABASE_DEFAULT,'')) as [Description],
                 ROUND(ConsumptionAverage , 0) ConsumptionAverage, 
	             Consumption,
	             NULL BankTitle,
	             NULL BankCode,
	             CommercialCount CommercialUnit,
	             DomesticCount DomesticUnit,
	             OtherCount OtherUnit,
	             EmptyCount EmptyUnit,
	             ISNULL(HouseholdCount, 0) HouseholderNumber,
	             ContractCapacity ContractualCapacity,
	             UsageId UsageSellId,
	             UsageId2 UsageConsumptionId,
	             UsageTitle UsageSellTitle,
	             UsageTitle2 UsageConsumptionTitle,
                 NULL AS PayDateJalali,
                 TypeCode,
                 BranchTypeId,
                 BranchType BranchTypeTitle,
           	     CounterStateCode,
           	     CounterStateTitle,
                 ReadingStateTitle,
                 OldDbDel IsReturned
             from [CustomerWarehouse].dbo.Bills
             LEFT Join [Db70].dbo.CounterVaziat v On
            	CounterStateCode=v.MoshtarakinId
             where 
                (BillId)=@billId 
             union
             select all
                 TRIM(BillId) BillId,
	             Id,
	             0 PreviousMeterNumber,
	             0 NextMeterNumber,
	             NULL PreviousMeterDate,
	             NULL CurrentMeterDate,
                 0 Duration,
	             RegisterDay RegisterDate,
	             0 DebtAmount, 
	             Amount CreditAmount,
	             N'پرداخت' [Description],
	             0 ConsumptionAverage,
	             0 Consumption,
	             BankName BankTitle,
	             BankCode BankCode,
	             0 CommercialUnit,
	             0 DomesticUnit,
	             0 OtherUnit,
	             0 EmptyUnit,
	             0 HouseholderNumber,
	             0 ContractCapacity,
	             0 UsageSellId,
	             0 UsageConsumptionId,
	             '' UsageSellTitle,
	             '' UsageConsumptionTitle,
                 PayDateJalali,
                 0 TypeCode,
                 0 BranchTypeId ,
                 '-' BranchTypeTitle,
           	     0 CounterStateCode,
           	     '-' CounterStateTitle,
                 '-' ReadingStateTitle,
                 0 IsReturned
             from [CustomerWarehouse].dbo.Payments
             where 
                (BillId)=@billId  ";
            string removedBillsQuery = @" 
             union all
             select
	             TRIM(BillId) BillId ,
                 Id,
                 PreviousNumber PreviousMeterNumber,
                 NextNumber NextMeterNumber, 
                 PreviousDay PreviousMeterDate,
                 NextDay CurrentMeterDate,
                 0 Duration,
                 RegisterDay RegisterDate,
                 SumItems DebtAmount,
                 0 CreditAmount,
                 N'ابطال قبض' [Description],
                 0 ConsumptionAverage, 
                 Consumption,
                 NULL BankTitle,
                 NULL BankCode,
                 0 CommercialUnit,
                 0 DomesticUnit,
                 0 OtherUnit,
                 0 EmptyUnit,
                 0 HouseholderNumber,
                 0 ContractualCapacity,
                 0 UsageSellId,
                 0 UsageConsumptionId,
                 '' UsageSellTitle,
                 '' UsageConsumptionTitle,
                 NULL AS PayDateJalali,
                 17 TypeCode,
                 0 BranchTypeId,
                 '-' BranchTypeTitle,
           	     0 CounterStateCode,
           	     '-' CounterStateTitle,
                 '-' ReadingStateTitle,
                 0 IsReturned
             from [CustomerWarehouse].dbo.RemovedBills
             where 
                (BillId=@billId )";

            return hasRemovedBills ? $"{withoutRemovedBillsQuery} {removedBillsQuery}" : withoutRemovedBillsQuery;
        }
        private string GetSubscriptionEventHeaderQuery()
        {
            return @"Select 
                    	TRIM(c.FirstName)+' '+TRIM(c.SureName) AS FullName,
                    	TRIM(c.ReadingNumber) ReadingNumber,
						c.BillId,
						TRIM(c.Address) Address,
						c.CustomerNumber,
						c.CustomerNumber AS LastCustomerNumber,
						c.BillId AS LastBillId,
						c.GuildTitle AS GuildTitle,
						'-' AS JobTitle,
                    	c.UsageTitle AS UsageTitle,
                    	c.CommercialCount+c.DomesticCount+c.OtherCount AS TotalUnit,
                    	c.ContractCapacity AS ContractualCapacity,
						0 AS HasTag,
                    	c.EmptyCount AS EmptyUnit,
                    	c.FamilyCount AS HouseholdNumber,
                    	c.WaterDiameterTitle AS MeterDiameterTitle,
                    	c.MainSiphonTitle AS SiphonDiameterTitle,
                    	0 AS MeterTagCount,
                    	c.BranchType AS UsageStateTitle,
                    	c.WaterRequestDate,
                    	c.SewageRequestDate,
                        c.PhysicalWaterInstallDateJalali AS WaterInstallationDate,
                    	c.SewageInstallDate AS SewageInstallationDate,
						'-' AS WaterReplacementDate,
						'-' AS WaterReplacementNumber,
                        c.ZoneId AS ZoneId,
						c.ZoneTitle,
						t46.C0 RegionId,
						t46.C2 RegionTitle,
						c.DeletionStateTitle DeletionStateTitle,
						c.BranchType BranchTypeTitle
                    From [CustomerWarehouse].dbo.Clients c
					Join [Db70].dbo.T51 t51
						ON c.ZoneId=t51.C0
					Join [Db70].dbo.T46 t46
						ON t51.C1=t46.C0
                    Where
						c.ToDayJalali IS NULL AND
						c.BillId=@billId ";
        }
        private string GetWaterReplacementDateInHeaderQuery()
        {
            return @"Select
                    	m.ChangeDateJalali AS WaterReplacementDate,
                    	m.MeterNumber AS WaterReplacementNumber
                    From [CustomerWarehouse].dbo.MeterChange m
                    Where
                    	m.CustomerNumber=@customerNumber AND
                    	m.ZoneId=@zoneId
                    Order By m.RegisterDateJalali Desc";
        }

        private string GetSubscriptionEventsQueryByZoneAndRegisterDay()
        {
            string query = @"
            use CustomerWarehouse
            select
	            TRIM(BillId) BillId, Id,PreviousNumber PreviousMeterNumber,NextNumber NextMeterNumber, PreviousDay PreviousMeterDate,NextDay CurrentMeterDate,RegisterDay RegisterDate,SumItems DebtAmount,0 CreditAmount,TypeId as [Description], ConsumptionAverage, NULL BankTitle
            from [CustomerWarehouse].dbo.Bills
            where 
	            ZoneId=@zoneId AND 
	            RegisterDay=@registerDate AND 
	            TRIM(ReadingNumber) BETWEEN @fromReadingNumber AND @toReadingNumber";
            return query;
        }

        public async Task<IEnumerable<BranchEventsDto>> GetBranchEventDtos(string billId)
        {
            string query = GetBranchEventsSummaryQuery();
            IEnumerable<BranchEventsDto> result = await _sqlReportConnection.QueryAsync<BranchEventsDto>(query, new { billId = billId });
            if (result.Any())
            {
                result = result.OrderBy(i => i.RegisterDate);
            }
            return result;

        }
        private string GetBranchEventsSummaryQuery()
        {
            string query =
                @"USE [CustomerWarehouse]
                SELECT 
                    N'صدور صورتحساب' [Description],
                    TrackNumber, 
                    RegisterDay RegisterDate,
                    AmountSum DebtAmount ,
                    0 CreditAmount 
                from [TerminatedRequestsV2]
                WHERE TRIM(BillId)=@billId
                UNION
                SELECT 
                    N'پرداخت'+ N'('+ BankName+' '+PaymentGateway+N')' [Description],
                    '' TrackNumber,
                    RegisterDay RegisterDate,
                    0 DebtAmount, 
                    Amount CreditAmount
                FROM [PaymentsEn]
                WHERE TRIM(BillId)=@billId";
            return query;
        }
        private string GetSubscriptionEventsQuerybyZone()
        {
            string query = @"
            use CustomerWarehouse
            select
	            TRIM(BillId) BillId, Id,PreviousNumber PreviousMeterNumber,NextNumber NextMeterNumber, PreviousDay PreviousMeterDate,NextDay CurrentMeterDate,RegisterDay RegisterDate,SumItems DebtAmount,0 OweAmount,TypeId as [Description], ConsumptionAverage, NULL BankTitle
            from [CustomerWarehouse].dbo.Bills
            where 
	            ZoneId=@zoneId AND 
	            TRIM(ReadingNumber) BETWEEN @fromReadingNumber AND @toReadingNumber";
            return query;
        }
    }
}
