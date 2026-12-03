using Aban360.CalculationPool.Domain.Features.Bill.Dtos.Queries;
using Aban360.Common.BaseEntities;
using Aban360.Common.Db.Dapper;
using Aban360.Common.Exceptions;
using Aban360.Common.Literals;
using Aban360.OldCalcPool.Domain.Constants;
using Aban360.OldCalcPool.Domain.Features.Processing.Dto.Commands;
using Aban360.OldCalcPool.Domain.Features.Processing.Dto.Queries.Input;
using Aban360.OldCalcPool.Domain.Features.Processing.Dto.Queries.Output;
using Aban360.OldCalcPool.Domain.Features.WaterReturn.Dto.Queries;
using Aban360.OldCalcPool.Persistence.Features.Processing.Queries.Contracts;
using Dapper;
using DNTPersianUtils.Core;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.Configuration;
using System.Data;

namespace Aban360.OldCalcPool.Persistence.Features.Processing.Queries.Implementations
{
    internal sealed class BedBesQueryService : AbstractBaseConnection, IBedBesQueryService
    {
        private const int BulkCommandTimeoutSeconds = 300;

        string _manualBillTitle = "قبوض دستی";
        public BedBesQueryService(IConfiguration configuration)
            : base(configuration)
        {
        }

        public async Task<bool> HasConsecutiveSelfClaimBills(int zoneId, int customerNumber, int periodLimit)
        {
            if (periodLimit <= 0)
            {
                throw new ArgumentOutOfRangeException(nameof(periodLimit));
            }

            string dbName = GetDbName(zoneId);
            string query = $@"SELECT CASE
                    WHEN COUNT(*) = @periodLimit
                     AND SUM(CASE WHEN Mamor = @selfClaimCode THEN 1 ELSE 0 END) = @periodLimit
                    THEN 1
                    ELSE 0
                END
                FROM
                (
                    SELECT TOP (@periodLimit) Mamor
                    FROM [{dbName}].dbo.bed_bes
                    WHERE town = @zoneId
                      AND radif = @customerNumber
                      AND del = 0
                      AND cod_vas NOT IN (4, 7, 8)
                    ORDER BY date_bed DESC, id DESC
                ) AS LastBills";

            return await _sqlReportConnection.QuerySingleAsync<bool>(query, new
            {
                zoneId,
                customerNumber,
                periodLimit,
                selfClaimCode = (int)FreeGenerateBillOperatorCodeEnum.SelfClaimRemote
            });
        }

        public async Task<BedBesSmsDto> GetSmsDto(string billId, int zoneId, int customerNumber)
        {
            string dbName = GetDbName(zoneId);
            string query = GetLatest(dbName);
            var @params = new
            {
                customerNumber,
                zoneId
            };
            BedBesSmsDto bedBesSmsDto = await _sqlReportConnection.QuerySingleOrDefaultAsync<BedBesSmsDto>(query, @params);
            return bedBesSmsDto;
        }
        public async Task<BedBesConsumptionOutputDto> Get(string billId)
        {
            string zoneIdQueryString = GetZoneIdQuery();
            ZoneIdAndCustomerNumberOutputDto zoneIdAndCustomerNumber = await _sqlReportConnection.QueryFirstOrDefaultAsync<ZoneIdAndCustomerNumberOutputDto>(zoneIdQueryString, new { billId });
            if (zoneIdAndCustomerNumber == null)
            {
                throw new InvalidBillIdException(ExceptionLiterals.BillIdNotFound + billId);
            }
            string DataBaseName = GetDbName(zoneIdAndCustomerNumber.ZoneId);
            string customerInfoQueryString = GetBedBesConsumptionDataQuery(DataBaseName);
            BedBesConsumptionOutputDto result = await _sqlReportConnection.QueryFirstOrDefaultAsync<BedBesConsumptionOutputDto>(customerInfoQueryString, new { billId });

            return result;
        }
        public async Task<BedBesDataInfoOutptuDto> GetInAtlas(int id)
        {
            string dbName = "Atlas";
            string customerInfoQueryString = GetBedBesByIdQuery(dbName);
            BedBesDataInfoOutptuDto result = await _sqlReportConnection.QueryFirstOrDefaultAsync<BedBesDataInfoOutptuDto>(customerInfoQueryString, new { Id = id });

            return result;
        }
        public async Task<BedBesWithAmountOutputDto> GetLatest(ZoneIdAndCustomerNumberOutputDto input)
        {
            string dbName = GetDbName(input.ZoneId);
            string query = GetLatestBedBesWithAmount(dbName);
            BedBesWithAmountOutputDto result = await _sqlReportConnection.QueryFirstOrDefaultAsync<BedBesWithAmountOutputDto>(query, new { input.ZoneId, input.CustomerNumber });
            if (result is null || result.ZoneId <= 0)
            {
                throw new InvalidBillIdException(ExceptionLiterals.InvalidBillId);
            }

            return result;
        }
        public async Task<IEnumerable<BillsCanRemoveOutputDto>> GetToRemove(RemovedBillSearchDto input)
        {
            string dbName = GetDbName(input.ZoneId);
            //string dbName = "Atlas";
            string query = GetBedBesListToRemoveOrReturn(dbName, true);

            IEnumerable<BillsCanRemoveOutputDto> result = await _sqlReportConnection.QueryAsync<BillsCanRemoveOutputDto>(query, input);
            if (result is null || !result.Any())
            {
                throw new RemovedBillException(ExceptionLiterals.NotFoundBillsToRemoved);
            }
            return result;
        }
        public async Task<RemoveBillDataInputDto> GetToRemove(RemoveBillGetDto input)
        {
            string dbName = GetDbName(input.ZoneId);
            //string dbName = "Atlas";
            string query = GetBedBesToRemove(dbName);

            RemoveBillDataInputDto result = await _sqlReportConnection.QueryFirstOrDefaultAsync<RemoveBillDataInputDto>(query, input);
            if (result is null || result.Id <= 0)
            {
                throw new RemovedBillException(ExceptionLiterals.InvalidId);
            }
            return result;
        }
        public async Task<IEnumerable<BillsCanReturnOutputDto>> GetToReturned(ReturnBillSearchDto input)
        {
            string dbName = GetDbName(input.ZoneId);
            //string dbName = "Atlas";
            string query = GetBedBesListToRemoveOrReturn(dbName, false);

            IEnumerable<BillsCanReturnOutputDto> result = await _sqlReportConnection.QueryAsync<BillsCanReturnOutputDto>(query, input);
            if (result is null || !result.Any())
            {
                throw new ReturnedBillException(ExceptionLiterals.NotFoundBillsToReturned);
            }
            return result;
        }
        public async Task<IEnumerable<ReturnedBillsOutputDto>> Returned(int zoneId)
        {
            string dbName = GetDbName(zoneId);
            string query = GetReturnedBedBesDateLockQuery(dbName);
            IEnumerable<ReturnedBillsOutputDto> result = await _sqlReportConnection.QueryAsync<ReturnedBillsOutputDto>(query, new { zoneId });
            return result;
        }
        public async Task<IEnumerable<BillsCanRemoveOutputDto>> Get(BillToReturnInputDto input)
        {
            //string dbName = GetDbName(input.ZoneId);
            string dbName = "Atlas";
            string query = GetBillToReturnQuery(dbName);

            IEnumerable<BillsCanRemoveOutputDto> result = await _sqlReportConnection.QueryAsync<BillsCanRemoveOutputDto>(query, input);
            if (result is null || !result.Any())
            {
                throw new ReturnedBillException(ExceptionLiterals.NotFoundBillsToReturned);
            }
            return result;
        }
        public async Task<ReportOutput<ManualBillHeaderOutputDto, ManualBillDataOutputDto>> Get(ManualBillInputDto input)
        {
            string query = GetManualBedBesQuery();
            IEnumerable<ManualBillDataOutputDto> data = await _sqlReportConnection.QueryAsync<ManualBillDataOutputDto>(query, input);
            ManualBillHeaderOutputDto header = new()
            {
                FromDateJalali = input.FromDateJalali,
                ToDateJalali = input.ToDateJalali,
                RecordCount = data.Count(),
                ReportDateJalali = DateTime.Now.ToShortPersianDateString(),
                ConumptionAverage = data.Count() > 0 ? data.Average(x => x.ConsumptionAverage) : 0,
            };

            ReportOutput<ManualBillHeaderOutputDto, ManualBillDataOutputDto> result = new(_manualBillTitle, header, data);
            return result;
        }
        public async Task<float> GetPreviousBill(int zoneId, int customerNumber, string dateJalali)
        {
            string dbName = GetDbName(zoneId);
            string query = GetPrviousBill(dbName);
            var @params = new
            {
                zoneId = zoneId,
                customerNumber = customerNumber,
                nexDay = dateJalali
            };
            float rate = await _sqlReportConnection.QueryFirstOrDefaultAsync<float>(query, @params);
            return rate;
        }
        public async Task<float?> GetAverage(int zoneId, int customerNumber, string fromDate, string toDate)
        {
            string dbName = GetDbName(zoneId);
            string query = GetAverageQuery(dbName);
            var @params = new
            {
                zoneId,
                customerNumber,
                fromDate,
                toDate
            };
            float? rate = await _sqlReportConnection.QueryFirstOrDefaultAsync<float?>(query, @params);
            return rate;
        }
        public async Task<IEnumerable<BedBesCreateDto>> Get(ZoneCustomerFromToDateDto input)
        {
            string dbName = GetDbName(input.ZoneId);
            //string dbName = "Atlas";
            string query = GetListByFromToDate(dbName);
            IEnumerable<BedBesCreateDto> result = await _sqlReportConnection.QueryAsync<BedBesCreateDto>(query, input);
            return result;
        }
        public async Task<int> GetCountInDateBed(int zoneId, int customernumber, string date, bool isPreviousDate, bool includeReturned = false)
        {
            string dbName = GetDbName(zoneId);
            //string dbName = "Atlas";
            string query = GetCountInDateBedQuery(dbName);
            var @params = new
            {
                zoneId = zoneId,
                customerNumber = customernumber,
                isPreviousDate = isPreviousDate,
                includeReturned,
                date = date
            };
            int count = await _sqlReportConnection.QueryFirstOrDefaultAsync<int>(query, @params);
            return count;
        }
        public async Task<BedBesWithConsumptionOutputDto> GetPrevious(ZoneIdAndCustomerNumberOutputDto input, string dateJalali)
        {
            string dbName = GetDbName(input.ZoneId);
            string query = GetPreviousBedBesQuery(dbName);
            BedBesWithConsumptionOutputDto? previousBill = await _sqlReportConnection.QueryFirstOrDefaultAsync<BedBesWithConsumptionOutputDto>(query, new { input.CustomerNumber, dateJalali });
            if (previousBill is null || previousBill.ZoneId <= 0)
            {
                return new BedBesWithConsumptionOutputDto()
                {
                    ZoneId = input.ZoneId,
                    CustomerNumber = input.CustomerNumber,
                    previousNumber = 0,
                    PreviousDateJalali = string.Empty,
                    CurrentNumber = 0,
                    CurrentDateJalali = string.Empty,
                    Consumption = 0,
                    ConsumptionAverage = 0
                };
            }
            return previousBill;
        }
        public async Task<IEnumerable<PreviousBillsInfoDto>> GetPreviousBillsInfo(ZoneIdAndCustomerNumber input)
        {
            string dbName = GetDbName(input.ZoneId);
            string query = GetPreviousBillsInfoQuery(dbName);
            IEnumerable<PreviousBillsInfoDto> datas = await _sqlReportConnection.QueryAsync<PreviousBillsInfoDto>(query, input);
            return datas;
        }
        public async Task<IEnumerable<string>> GetMoreThanToleranceBill(ICollection<BedBesCreateDto> inputDto)
        {
            int zoneId = (int)(inputDto?.FirstOrDefault()?.Town ?? 0);
            string dbName = GetDbName(zoneId);

            var table = new DataTable();
            table.Columns.Add("InputBillId", typeof(string));
            table.Columns.Add("InputDateJalali", typeof(string));

            foreach (var item in inputDto)
            {
                table.Rows.Add(item.ShGhabs1, item.TodayDate);
            }

            var createTmpTable = @"Create table #tempInput
                                    (
                                        InputBillId nvarchar(20)  not Null,
                                        InputDateJalali nvarchar(10) not Null
                                    );
                                    Create Nonclustered Index IX_tempInput_InputBillId
                                        On #tempInput(InputBillId);";
            SqlConnection connection = _sqlReportConnection;
            if (connection.State != ConnectionState.Open)
            {
                connection.Open();
            }
            await connection.ExecuteAsync(
                createTmpTable,
                commandTimeout: BulkCommandTimeoutSeconds);
            using (var bulkCopy = new SqlBulkCopy(connection))
            {
                bulkCopy.DestinationTableName = "#tempInput";
                bulkCopy.BatchSize = 5000;
                bulkCopy.BulkCopyTimeout = BulkCommandTimeoutSeconds;
                bulkCopy.ColumnMappings.Add("InputBillId", "InputBillId");
                bulkCopy.ColumnMappings.Add("InputDateJalali", "InputDateJalali");

                await bulkCopy.WriteToServerAsync(table);
            }

            string query = @$";With Cte As(
                            	Select 
                            		b.sh_ghabs1 BillId,
                            		b.date_bed PreviousDateJalali,
                                    t.InputDateJalali,
                            		Rn = Row_Number() Over(Partition By b.radif Order By b.date_bed Desc)
                            	From [{dbName}].dbo.bed_bes b
                                Inner Join #tempInput t
                                	On t.InputBillId Collate Arabic_CI_AS = b.sh_ghabs1 Collate Arabic_CI_AS
                                Where b.town = @zoneId
                            )
                            Select b.BillId
                            From Cte b
                            Where 
                                b.Rn=1 AND
                                CustomerWarehouse.dbo.PersianToMiladi(b.InputDateJalali) < DATEADD(DAY,+5,CustomerWarehouse.dbo.PersianToMiladi(b.PreviousDateJalali));";
            var result = await connection.QueryAsync<string>(
                query,
                new { zoneId },
                commandTimeout: BulkCommandTimeoutSeconds);
            return result;
        }
        public async Task<BedBesItemsOutputDto> GetTankerBill(TankerSaleKey input, string registerDateJalali)
        {
            string dbName = GetDbName(input.ZoneId);
            string query = GetTankerBillQuery(dbName);
            BedBesItemsOutputDto? result = await _sqlReportConnection.QuerySingleOrDefaultAsync<BedBesItemsOutputDto>(
                query, new { input.ZoneId, input.CustomerNumber, input.Barge, registerDateJalali });
            if (result is null)
            {
                throw new InvalidBillIdException(ExceptionLiterals.NotFoundCustomer);
            }
            return result;
        }
        public async Task<IEnumerable<BedBesWithDelOutputDto>> GetByDateInterval(ZoneCustomerFromToDateDto input, string dbName)
        {
            string query = GetIdWithDateIntervalQuery(dbName);
            IEnumerable<BedBesWithDelOutputDto> result = await _sqlReportConnection.QueryAsync<BedBesWithDelOutputDto>(query, input);
            return result;
        }
        public async Task<int> GetAfterDate(ZoneCustomerToDateDto input, string dbName)
        {
            string query = GetCountAfterDateQuery(dbName);
            int count = await _sqlReportConnection.QueryFirstOrDefaultAsync<int>(query, input);
            return count;
        }

        public async Task<BedBesPreviousNumberAndDateOutputDto?> GetPreviousDateAndNumber(ZoneIdAndCustomerNumber input, string billId, bool hasException)
        {
            string dbName = GetDbName(input.ZoneId);
            IEnumerable<int> validReturnCause = await GetLastMeterValid();

            string query = GetPreviousMeterDateAndNumberQuery(dbName);
            BedBesPreviousNumberAndDateOutputDto? result = await _sqlReportConnection.QueryFirstOrDefaultAsync<BedBesPreviousNumberAndDateOutputDto>(query, new { input.ZoneId, input.CustomerNumber, validReturnCause });
            //if (result is null && hasException)
            //{
            //    throw new InvalidBillCommandException(ExceptionLiterals.InvalidBedBesPreviousNumberAndDate(billId));
            //}

            return result;
        }
        public async Task<IEnumerable<BedBesPreviousNumberAndDateOutputDto>> GetPreviousDateAndNumber(IDbConnection connection, IDbTransaction transaction, int zoneId, ICollection<int> customerNumbers)
        {
            await CreateCustomerNumbersBulkCopy(connection, transaction, customerNumbers, zoneId, batchSize: 10000, tableName: "#TempCustomerNumbersForGetPreviousBills");

            IEnumerable<int> validReturnCause = await GetLastMeterValid();
            string query = GetPreviousMeterDateAndNumberByBulkCopyQuery(GetDbName(zoneId));
            IEnumerable<BedBesPreviousNumberAndDateOutputDto> result = await connection.QueryAsync<BedBesPreviousNumberAndDateOutputDto>(
                query,
                new { validReturnCause },
                transaction,
                commandTimeout: BulkCommandTimeoutSeconds);
            return result;
        }
        public async Task<IEnumerable<ZoneIdAndCustomerNumber>> GetInvalidLastBillByWithSqlBulk(IDbConnection connection, IDbTransaction transaction, int zoneId, ICollection<int> customerNumbers)
        {
            await CreateCustomerNumbersBulkCopy(connection, transaction, customerNumbers, zoneId, batchSize: 10000, tableName: "#TempCustomerNumbersForGetInvalid");

            string query = GetInvalidPreviousBedBesBySqlBulkCopyQuery(GetDbName(zoneId));
            IEnumerable<ZoneIdAndCustomerNumber> result = await connection.QueryAsync<ZoneIdAndCustomerNumber>(query, null, transaction);
            return result;
        }
        private async Task<IEnumerable<int>> GetLastMeterValid()
        {
            string query = GetLastMeterValidQuery();
            IEnumerable<int> result = await _sqlReportConnection.QueryAsync<int>(query, null);

            return result;
        }
        private async Task CreateCustomerNumbersBulkCopy(IDbConnection connection, IDbTransaction transaction, ICollection<int> customerNumbers, int zoneId, int batchSize, string tableName)
        {
            await connection.ExecuteAsync(
                @$"Create Table {tableName} (ZoneId int Not Null, CustomerNumber int Not Null);
                   Create Clustered Index IX_TempCustomerNumbers_ZoneId_CustomerNumber
                       On {tableName}(ZoneId, CustomerNumber);",
                param: null,
                transaction: transaction,
                commandTimeout: BulkCommandTimeoutSeconds);

            var table = new DataTable();
            table.Columns.Add("ZoneId", typeof(int));
            table.Columns.Add("CustomerNumber", typeof(int));
            foreach (var item in customerNumbers)
            {
                table.Rows.Add(zoneId, item);
            }

            using (var bulkCopy = new SqlBulkCopy((SqlConnection)connection, SqlBulkCopyOptions.Default, (SqlTransaction)transaction))
            {
                bulkCopy.DestinationTableName = tableName;
                bulkCopy.BatchSize = batchSize;
                bulkCopy.BulkCopyTimeout = BulkCommandTimeoutSeconds;
                await bulkCopy.WriteToServerAsync(table);
            }
        }
        public async Task<IEnumerable<BillReadingListDataOutputDto>> Get(BillReadingListInputDto input)
        {
            string dbName = GetDbName(input.ZoneId);
            string query = GetBillReadingListQuery(dbName, input.ZoneId);
            IEnumerable<BillReadingListDataOutputDto> data = await _sqlReportConnection.QueryAsync<BillReadingListDataOutputDto>(query, input);
            return data;
        }
        public async Task<IEnumerable<InvalidPaymentIdDataOutputDto>> Get(InvalidPaymentIdInputDto input)
        {
            string dbName = GetDbName(input.ZoneId);
            string query = GetInvalidPaymentIdQuery(dbName);
            IEnumerable<InvalidPaymentIdDataOutputDto> result = await _sqlReportConnection.QueryAsync<InvalidPaymentIdDataOutputDto>(query, input);
            return result;
        }
        private string GetBedBesConsumptionDataQuery(string dataBaseName)
        {
            return @$"Select Top 1 
                        rate as ConsumptionAverage
                    From [{dataBaseName}].dbo.bed_bes 
                    Where 
                    	TRIM(sh_ghabs1)=@billId AND
                    	cod_vas NOT IN (4,7,8)
                    Order By 
                    	today_date DESC,
                    	pri_date DESC";
        }
        private string GetBedBesByIdQuery(string dbName)
        {
            return @$"Select 
                        sh_ghabs1 as BillId,
	                    pri_date as PreviousDateJalali,
	                    today_date as CurrentDateJalali,
	                    date_bed as DateBed,
	                    cod_vas as CounterStateCode,
	                    serial as BodySerial
                    From [{dbName}].dbo.bed_bes 
                    Where 
                    	Id=@Id AND
                    	cod_vas NOT IN (4,7,8)";
        }
        private string GetLatestBedBesWithAmount(string dbName)
        {
            return $@"Select top 1
                    	town ZoneId,
                    	radif CustomerNumber,
                    	pard Payable,
						pri_date PreviousDateJalali,
						today_date CurrentDateJalali,
						pri_no PreviousMeterNumber,
						today_no CurrentMeterNumber,
						rate ConsumptionAverage,
						masraf Consumption, 
                        date_bed RegisterDateJalali
                    From [{dbName}].dbo.bed_bes
                    Where 
                    	town=@zoneId AND
                    	radif=@customerNumber 
					Order By date_bed Desc, id Desc";
        }
        private string GetZoneIdQuery()
        {
            return @"Select c.ZoneId,c.CustomerNumber
                    From [CustomerWarehouse].dbo.Clients c
                    Where 
                    	c.BillId=@billId AND
                    	c.ToDayJalali IS NULL";
        }
        private string GetBedBesListToRemoveOrReturn(string dbName, bool isRemove)
        {
            string top1 = isRemove ? " TOP 1 " : string.Empty;
            string condition = isRemove ?
                $"JOIN [{dbName}].dbo.variab v ON b.town=v.town AND b.date_bed collate Persian_100_CI_AI>=v.date_check" :
                string.Empty;
            return @$"SELECT {top1}
                    	b.id,
                    	b.town as ZoneId,
						t51.C2 as ZoneTitle,
                    	b.radif as CustomerNumber,
						TRIM(m.name) + ' ' + TRIM(m.family) FullName,
						TRIM(m.address) Address,
                    	b.pri_no as PreviousNumber, 
                    	b.today_no as CurrentNumber,
                    	b.pri_date as PreviousDateJalali,
                    	b.today_date as CurrentDateJalali,
                    	b.date_bed as RegisterDateJalali,
                    	b.masraf as Consumption,
                    	b.rate as MonthlyConsumption,
                    	b.pard as Payable,
                    	b.baha as SumItems,
                    	b.kasr_ha as Discount,
                    	b.mamor as AgentCode,
                        TRIM(b.sh_pard1) as PaymentId,
                    	TRIM(b.sh_ghabs1) as BillId,
                    	t41.C1 as UsageTitle,
                    	t7.C1 as BranchTypeTitle,
                    	b.fix_mas as ContractualCapacity,
                    	b.Khali_s as EmptyUnit,
                    	b.tedad_mas as DomesticUnit,
                    	b.tedad_tej as CommercialUnit,
                    	b.tedad_vahd as OtherUnit,
                    	b.ted_khane as HouseholdNumber,
						b.del as IsReturned,
                        IIF(b.cod_enshab IN (1,3), 1, 0) IsDomestic
                    FROM [{dbName}].dbo.bed_bes b
					Left JOIN [{dbName}].dbo.members m
						ON b.town=m.town AND b.radif=m.radif
                    {condition}
                    JOIN [Db70].dbo.T41 t41 
                    	ON b.cod_enshab=t41.C0
                    JOIN [Db70].dbo.T7 t7 
                    	ON b.noe_va=t7.C0
					JOIN [Db70].dbo.T51 t51
						ON b.town=t51.c0
                    WHERE 
                    	b.date_bed>=@ComparisonDateJalali AND
                    	b.town=@ZoneId AND
                    	b.radif=@CustomerNumber
                    ORDER BY b.date_bed DESC, b.id DESC";
        }
        private string GetReturnedBedBesDateLockQuery(string dbName)
        {
            return @$"SELECT 
                    	r.id,
                    	r.town as ZoneId,
						t51.C2 as ZoneTitle,
                    	r.radif as CustomerNumber,
						TRIM(m.name) + ' ' + TRIM(m.family) FullName,
						TRIM(m.address) Address,
                    	r.pri_no as PreviousNumber, 
                    	r.today_no as CurrentNumber,
                    	r.pri_date as PreviousDateJalali,
                    	r.today_date as CurrentDateJalali,
                    	r.date_bed as RegisterDateJalali,
                    	r.masraf as Consumption,
                    	r.rate as MonthlyConsumption,
                    	r.pard as Payable,
                    	r.baha as SumItems,
                    	r.mamor as AgentCode,
                    	TRIM(m.bill_id) as BillId,
                    	t41.C1 as UsageTitle,
                    	t7.C1 as BranchTypeTitle,
                    	m.fix_mas as ContractualCapacity,
                    	r.tedad_mas as DomesticUnit,
                    	r.tedad_tej as CommercialUnit,
                    	r.tedad_vahd as OtherUnit,
                    	r.ted_khane as HouseholdNumber,
						r.modat Duration,
						r.elat ReturnCauseId,
						rc.Title ReturnCauseTitle,
						r.jalase_no MinutesNumber,
						r.ted_ghabs BillCount
                    FROM [{dbName}].dbo.REPAIR r
					Left JOIN [{dbName}].dbo.members m
						ON r.town=m.town AND r.radif=m.radif
                    Join [{dbName}].dbo.variab v
						ON r.town=v.town AND r.date_bed collate Persian_100_CI_AI>=v.date_check
                    JOIN [Db70].dbo.T41 t41 
                    	ON r.cod_enshab=t41.C0
                    JOIN [Db70].dbo.T7 t7 
                    	ON r.noe_va=t7.C0
					JOIN [Db70].dbo.T51 t51
						ON r.town=t51.c0
					JOIN [Db70].dbo.BillReturnCause rc
						ON r.elat=rc.Id
                    WHERE r.town = @ZoneId
                    ORDER BY r.radif DESC,r.date_bed Desc";
        }
        private string GetBedBesToRemove(string dbName)
        {
            return @$"SELECT	
                    	b.id,
                    	b.town as ZoneId,
                    	b.radif as CustomerNumber,
                        b.barge as Barge,
                    	b.pri_no as PreviousNumber, 
                    	b.today_no as CurrentNumber,
                    	TRIM(b.pri_date) as PreviousDateJalali,
                    	TRIM(b.today_date) as CurrentDateJalali,
                    	TRIM(b.date_bed) as RegisterDateJalali,
                    	b.masraf as Consumption,
                        TRIM(b.sh_pard1) as PaymentId,
						b.ab_baha as AbBahaAmount,
						b.fas_baha as FazelabAmount,
                    	b.baha as Baha,
                    	TRIM(m.bill_id) as BillId,
						b.kasr_ha Discount
                    FROM [{dbName}].dbo.bed_bes b
				    Join [{dbName}].dbo.members m
						ON b.town=m.town AND b.radif=m.radif
                    WHERE 
                    	b.id=@id";
        }
        private string GetBillToReturnQuery(string dbName)
        {
            return @"";
        }
        private string GetManualBedBesQuery()
        {
            return @"Select 
                    	b.sh_ghabs1 BillId,
                    	b.rate ConsumptionAverage,
                    	b.masraf Consumption,
                    	b.baha Amount,
                    	b.pri_date PreviousDateJalali,
                    	b.today_date CurrentDateJalali,
                    	b.pri_no PreviousNumber,
                    	b.today_no CurrentNumber,
                    	b.cod_vas CounterStateCode,
                    	cv.Title CounterStateTitle,
                    	b.town ZoneId,
                    	t51.C2 ZoneTitle
                    From [Atlas].dbo.bed_bes b
                    Left Join [Db70].dbo.T51 t51
                    	On b.town=t51.C0	
                    Left Join [Db70].dbo.CounterVaziat cv
                    	On b.cod_vas=cv.MoshtarakinId	
                    Where 
                    	b.operator=5 AND
                    	b.date_bed BETWEEN @FromDateJalali AND @ToDateJalali";
        }
        private string GetPrviousBill(string dbName)
        {
            return @$"Select top 1 rate
                    From [{dbName}].dbo.bed_bes
                    Where
                    	town=@zoneId AND
                    	radif=@customerNumber AND
                    	today_date<@nexDay AND
                        cod_vas=0
                    Order By date_bed Desc";
        }
        private string GetAverageQuery(string dbName)
        {
            return @$"use [{dbName}]
                    select AVG(rate) from bed_bes where 
                    radif=@customerNumber and today_date>=@fromDate and pri_date<@toDate AND
                    cod_vas NOT IN(1,2,3,4,5,6,7,8)";
        }
        private string GetListByFromToDate(string dbName)
        {
            return @$"SELECT
                        id AS Id,
                        town AS Town,
                        radif AS Radif,
                        eshtrak AS Eshtrak,
                        barge AS Barge,
                        pri_no AS PriNo,
                        today_no AS TodayNo,
                        pri_date AS PriDate,
                        today_date AS TodayDate,
                        abon_fas AS AbonFas,
                        fas_baha AS FasBaha,
                        ab_baha AS AbBaha,
                        ztadil AS Ztadil,
                        masraf AS Masraf,
                        shahrdari AS Shahrdari,
                        modat AS Modat,
                        date_bed AS DateBed,
                        jalase_no AS JalaseNo,
                        mohlat AS Mohlat,
                        baha AS Baha,
                        abon_ab AS AbonAb,
                        pard AS Pard,
                        jam  AS Jam,
                        cod_vas AS CodVas,
                        ghabs AS Ghabs,
                        del AS Del,
                        [type] AS Type,
                        cod_enshab  AS CodEnshab,
                        enshab AS Enshab,
                        elat AS Elat,
                        serial AS Serial,
                        ser AS Ser,
                        zaribfasl AS ZaribFasl,
                        ab_10 AS Ab10,
                        ab_20 AS Ab20,
                        tedad_vahd AS TedadVahd,
                        ted_khane AS TedKhane,
                        tedad_mas AS TedadMas,
                        tedad_tej AS TedadTej,
                        noe_va AS NoeVa,
                        jarime AS Jarime,
                        masjar AS Masjar,
                        sabt AS Sabt,
                        rate AS Rate,
                        operator AS Operator,
                        mamor AS Mamor,
                        taviz_date AS TavizDate,
                        zarib_cntr AS ZaribCntr,
                        zabresani AS Zabresani,
                        zarib_d AS ZaribD,
                        tafavot AS Tafavot,
                        kasr_ha AS KasrHa,
                        fix_mas AS FixMas,
                        sh_ghabs1 AS ShGhabs1,
                        sh_pard1 AS ShPard1,
                        TAB_ABN_A AS TabAbnA,
                        TAB_ABN_F AS TabAbnF,
                        TABS_FA AS TabsFa,    
                        NEWAB AS NewAb,
                        NEWFA AS NewFa,
                        bodjeh AS Bodjeh,
                        group1 AS Group1,
                        MAS_FAS AS MasFas,
                        FAZ AS Faz,
                        CHK_KARBARI AS ChkKarbari,
                        C200 AS C200, 
                        Ab_sevom AS AbSevom,
                        Ab_sevom1 AS AbSevom1,
                        Khali_s AS KhaliS,
                        edareh_k AS EdarehK,
                        Avarez AS Avarez
                    FROM [{dbName}].dbo.Bed_Bes
                    WHERE
                    	town=@zoneId AND
                    	radif=@customerNumber AND
						pri_date>= @FromDate AND today_date <=@ToDate AND
                        cod_vas NOT IN (4,7,8) --AND
                        --del=0
                    Order by date_bed";
        }
        private string GetCountInDateBedQuery(string dbName)
        {
            return @$"Select COUNT(1)
                        From [{dbName}].dbo.bed_bes
                        Where 
                        	town=@zoneId AND
                        	radif=@customerNumber AND
	                        ((@isPreviousDate=1 AND pri_date=@date) OR
	                        (@isPreviousDate<>1 AND today_date=@date)) AND
                            (@includeReturned = 1 OR del = 0)";
        }
        private string GetLatest(string dbName)
        {
            string query = @$"select top 1 
	                    TRIM(sh_ghabs1) BillId,
	                    TRIM(sh_pard1) PayId,
	                    pri_date PreviousDateJalali,
	                    today_date CurrentDateJalali,
	                    date_bed DateBed,
	                    mohlat Deadline,
	                    noe_va BranchTypeId,
	                    pri_no PreviousNumber,
	                    today_no CurrentNumber,
	                    kasr_ha Discount,
	                    pard Payable,
	                    baha SumCurrentItems,
	                    jam SumAll,
	                    cod_vas CounterStateCode,
	                    cod_enshab UsageId
                    from [{dbName}].dbo.bed_bes
                    where town=@zoneId and radif=@customerNumber and cod_vas not in (4,7,8)
                    order by date_bed desc, id desc";
            return query;
        }
        private string GetPreviousBedBesQuery(string dbName)
        {
            return $@"Select Top 1
                    	town ZoneId,
                    	radif CustomerNumber,
                    	pri_date PreviousDateJalali,
                    	pri_no PreviousNumber,
                    	today_date CurrentDateJalali,
                    	today_no CurrentNumber,
                        masraf Consumption,
						rate ConsumptionAverage
                    From [{dbName}].dbo.bed_bes
                    Where
                    	radif=@customerNumber AND
                    	today_date<=@dateJalali  AND
						cod_vas NOT IN (4,7,8)
					Order By date_bed Desc";
        }
        private string GetPreviousBillsInfoQuery(string dbName)
        {
            return @$"Select Top 10
                    	rate ConsumptionAverage,
                    	date_bed RegisterDateJalali,
						tedad_mas DomesticUnit ,
						tedad_tej CommercialUnit,
						tedad_vahd OtherUnit,
						Khali_s EmptyCount,
						cod_enshab UsageId,
						t41.C1 UsageTitle
                    From [{dbName}].dbo.bed_bes
					Join [Db70].dbo.T41 t41	
						On cod_enshab=t41.C0 
                    Where 
                    	town=@zoneId AND
                    	radif=@customerNumber AND
                    	cod_vas Not IN (4,7,8) AND
						del=0 
                    Order by date_bed Desc";
        }
        private string GetTankerBillQuery(string dbName)
        {
            return $@"Select 
                        b.id,
                        b.town ZoneId,
                        t51.C2 ZoneTitle,
                        t46.C0 RegionId,
                        t46.C2 RegionTitle,
                        b.radif CustomerNumber,
                        b.sh_ghabs1 BillId,
                        b.sh_pard1 PayId,
                        b.baha SumItems,
                        b.ab_baha Water,
                        b.shahrdari Tax,
                        b.bodjeh Budget
                     From [{dbName}].dbo.bed_bes b
                     Join [Db70].dbo.T51 t51
                         On b.town=t51.C0
                     Join [Db70].dbo.T46 t46
                         On t51.C1=t46.C0
                     Where b.town=@ZoneId AND b.radif=@CustomerNumber AND b.barge=@Barge
                         AND b.date_bed=@registerDateJalali AND b.cod_enshab=19 AND b.type='1'";
        }
        private string GetIdWithDateIntervalQuery(string dbName)
        {
            return $@"Select 
                            id,
                            del IsReturned
                    From [{dbName}].dbo.bed_bes
                    Where 
                    	radif=@CustomerNumber AND
                    	(pri_date>=@FromDate AND today_date<=@ToDate) AND
                        cod_vas NOT IN (4,7,8)";
        }
        private string GetPreviousMeterDateAndNumberQuery(string dbName)
        {
            return $@"With Cte As(
                        Select 
							b.id,
                            b.radif,
                    		b.date_bed,
                    		b.pri_date,
                    		b.today_date,
                    		b.pri_no,
                    		b.today_no,
                    		r.elat,
                    		b.del,
							b.cod_vas CounterStateCode,
							b.rate ConsumptionAverage,
							b.masraf Consumption,
                            Case 
                                When b.del = 0 And b.cod_vas In (4,7,8) Then NULL
                                When b.del = 0 And b.cod_vas Not In (4,7,8) Then b.today_no
                                When b.del = 1 And r.elat Not In @validReturnCause And b.cod_vas Not In (4,7,8) Then b.today_no
                                When b.del = 1 And r.elat Not In @validReturnCause And b.cod_vas In (4,7,8) Then NULL
                                Else NULL
                            End As PreviousNumber,
                    		Case 
                                When b.del = 0 And b.cod_vas In (4,7,8) Then NULL
                                When b.del = 0 And b.cod_vas Not In(4,7,8) Then b.today_date
                                When b.del = 1 And r.elat Not In @validReturnCause And b.cod_vas Not In (4,7,8) Then b.today_date
                                When b.del = 1 And r.elat Not In @validReturnCause And b.cod_vas In (4,7,8) Then NULL
                                Else NULL
                            End As PreviousDateJalali
                         From  [{dbName}].dbo.bed_bes b
                    	 Left Join [{dbName}].dbo.REPAIR r
                    		On b.town=r.town And b.radif=r.radif And b.pri_date>=r.pri_date And b.today_date<=r.today_date
                    	 Where b.radif=@CustomerNumber And b.town=@ZoneId
                    )
                    Select * 
					From 
					(	Select Top 1 
                            c.radif CustomerNumber,
                    		c.PreviousDateJalali,
                    		c.PreviousNumber,
							c.CounterStateCode,
							cv.Title CounterStateTitle,
							c.ConsumptionAverage,
							c.Consumption,
                            c.date_bed RegisterDateJalali
						From Cte c
						Join [Db70].dbo.CounterVaziat cv
							ON c.CounterStateCode=cv.MoshtarakinId
						Where PreviousNumber Is Not Null 
						Order By c.date_bed Desc ,c.Id Desc
					) LatestBill
					Union All
					Select  
							m.radif CustomerNumber,
                    		m.inst_ab PreviousDateJalali,
                    		0 PreviousNumber,
							0 CounterStateCode,
							N'عادی' CounterStateTitle,
							0 ConsumptionAverage,
							0 Consumption,
                            m.inst_ab RegisterDateJalali
					From [{dbName}].dbo.members m
					Where m.radif=@CustomerNumber And m.town=@ZoneId";
        }
        private string GetPreviousMeterDateAndNumberByBulkCopyQuery(string dbName)
        {
            return $@";With Cte As(
                        Select 
                            b.id,
                    		b.town,
                    		b.radif,
                    		b.date_bed,
                    		b.pri_date,
                    		b.today_date,
                    		b.pri_no,
                    		b.today_no,
                    		r.elat,
                    		b.del,
                    		b.cod_vas CounterStateCode,
                    		b.rate ConsumptionAverage,
                    		b.masraf Consumption,
							Case 
                                When b.del = 0 And b.cod_vas In (4,7,8) Then NULL
                                When b.del = 0 And b.cod_vas Not In (4,7,8) Then b.today_no
                                When b.del = 1 And r.elat Not In @validReturnCause And b.cod_vas Not In (4,7,8) Then b.today_no
                                When b.del = 1 And r.elat Not In @validReturnCause And b.cod_vas In (4,7,8) Then NULL
                                Else NULL
                            End As PreviousNumber,
                    		Case 
                                When b.del = 0 And b.cod_vas In (4,7,8) Then NULL
                                When b.del = 0 And b.cod_vas Not In(4,7,8) Then b.today_date
                                When b.del = 1 And r.elat Not In @validReturnCause And b.cod_vas Not In (4,7,8) Then b.today_date
                                When b.del = 1 And r.elat Not In @validReturnCause And b.cod_vas In (4,7,8) Then NULL
                                Else NULL
                            End As PreviousDateJalali
                    	From  [{dbName}].dbo.bed_bes b
                    	Left Join [{dbName}].dbo.REPAIR r
                    		On b.town=r.town And b.radif=r.radif And b.pri_date>=r.pri_date And b.today_date<=r.today_date
                    	Join #TempCustomerNumbersForGetPreviousBills t 
					       ON 	b.town = t.ZoneId AND b.radif = t.CustomerNumber 
                    ),
                    LastBills As (
                        Select 
                            c.town,
                            c.radif,
                            c.PreviousDateJalali,
                            c.PreviousNumber,
                            c.CounterStateCode,
                            cv.Title CounterStateTitle,
                            c.ConsumptionAverage,
                            c.Consumption,
                            c.date_bed RegisterDateJalali,
                            ROW_NUMBER() OVER (PARTITION BY c.town, c.radif ORDER BY c.date_bed Desc, c.Id Desc) As rn
                        From Cte c
                        Join [Db70].dbo.CounterVaziat cv
                            ON c.CounterStateCode = cv.MoshtarakinId
                        Where c.PreviousNumber Is Not Null
                    ),
                    ValidData As(
                    	Select 
                    	    town As ZoneId,
                    	    radif As CustomerNumber,
                    	    PreviousDateJalali,
                    	    PreviousNumber,
                    	    CounterStateCode,
                    	    CounterStateTitle,
                    	    ConsumptionAverage,
                    	    Consumption,
                            RegisterDateJalali
                    	From LastBills
                    	Where rn = 1
                    ),
                    InvlaidData As(
                    	Select 
                    		m.town As ZoneId,
                    	    m.radif As CustomerNumber,
                    	    m.inst_ab PreviousDateJalali,
                    	    0 PreviousNumber,
                    	    0 CounterStateCode,
                    	    N'عادی' CounterStateTitle,
                    	    0 ConsumptionAverage,
                    	    0 Consumption,
                            m.inst_ab RegisterDateJalali
                        From #TempCustomerNumbersForGetPreviousBills t 
                        Left Join ValidData vd
					        ON 	t.ZoneId = vd.ZoneId AND t.CustomerNumber = vd.CustomerNumber 
                        Join [{dbName}].dbo.members m
		                    On m.radif = t.CustomerNumber AND m.Town = t.ZoneId
                    	Where vd.CustomerNumber is null
                    )
                    Select *
                    From ValidData
                    Union All
                    Select *
                    From InvlaidData";
        }
        private string GetInvalidPreviousBedBesBySqlBulkCopyQuery(string dbName)
        {
            return $@";With CTE AS (
						Select 
							b.town,
							b.radif,
							b.today_date,
							b.today_no,
							b.rate,
							b.masraf,
							b.baha,
							b.cod_vas,
                            b.del,
							RN= ROW_NUMBER() OVER(Partition By b.radif Order By b.today_date DESC)
						From [{dbName}].dbo.bed_bes b
						Join #TempCustomerNumbersForGetInvalid t 
					        ON 	b.town = t.ZoneId AND b.radif = t.CustomerNumber 
					)
					Select
						c.radif as CustomerNumber,
						c.town ZoneId
					From CTE c
					Where 
                        c.RN=1 AND 
                        c.del=1 ;";
        }
        private string GetLastMeterValidQuery()
        {
            return @"Select Id
                    From [Db70].dbo.BillReturnCause
                    Where 
                        RemoveDateTime IS NULL AND
                        IsLastMeterValid = 1";
        }
        private string GetBillReadingListQuery(string dbName, int zoneId)
        {
            return $@";With Bills As
                    (
                    	Select 
                    		b.town ZoneId,
                    		t46.C2 ZoneTitle,
                    		TRIM(m.name) FirstName,
                    		TRIM(m.family) Surname,
                    		TRIM(m.name) + ' ' +TRIM(m.family) FullName,
                    		TRIM(b.eshtrak) ReadingNumber,
                    		b.cod_enshab UsageId,
                    		t41.C1 UsageTitle,
                    		b.tedad_tej CommercialUnit,
                    		b.tedad_mas DomesticUnit,
                    		b.tedad_vahd OtherUnit,
                    		b.date_bed RegisterDayJalali,
                    		b.today_date CurrentDateJalali,
                    		b.today_no CurrentNumber,
		                    b.cod_vas CounterStateCode,
		                    cv.Title CounterStateTitle,
		                    m.hasf DeletionStateId,
		                    d.Title DeletionStateTitle,
                    		Rn=ROW_NUMBER() OVER(Partition By b.radif,b.town Order By b.Date_bed Desc)
                    	From [{dbName}].dbo.bed_bes b
                    	Join [{dbName}].dbo.members m
                    		ON m.town=b.town AND m.radif=b.radif
                    	Join [Db70].dbo.T51 t51
                    		ON b.town=t51.C0
                    	Join [Db70].dbo.T46 t46
                    		ON t51.C1=t46.C0
                    	Join [Db70].dbo.T41 t41
                    		ON b.cod_enshab=t41.C0
	                    Join [Db70].dbo.CounterVaziat cv
	                    	ON b.cod_vas=cv.MoshtarakinId
	                    Join [Db70].dbo.DeletionState d
	                    	ON m.hasf=d.Id
                    	Where 
                            m.town={zoneId} AND
                            (TRIM(b.eshtrak) BETWEEN @FromReadingNumber AND @ToReadingNumber ) AND
		                    m.hasf IN (0,5)
                    )
                    Select Top 5000 * 
                    From Bills
                    Where Rn=1";
        }
        private string GetInvalidPaymentIdQuery(string dbName)
        {
            return @$"Select
                    	b.id,
                    	b.town ZoneId,
                    	t51.C2 ZoneTitle,
                    	t46.C0 RegionId,
                    	t46.C2 RegionTitle,
                    	b.radif CustomerNumber,
                    	TRIM(b.eshtrak) ReadingNumber,
                    	b.baha,
                    	b.jam,
                    	b.pard Payable,
                    	TRIM(b.sh_ghabs1) BillId,
                    	TRIM(b.sh_pard1) PaymentId,
                    	b.date_bed RegisterDateJalali,
                    	b.pri_date PreviousDateJalali,
                    	b.today_date CurrentDateJalali,
                    	b.pri_no PreviousNumber,
                    	b.today_no CurrentNumber,
                    	b.cod_vas CounterStateCode,
                    	cv.Title CounterStateTitle
                    From [{dbName}].dbo.bed_bes b
                    Join Db70.dbo.t51 t51
                    	ON b.town=t51.C0	
                    Join Db70.dbo.t46 t46
                    	ON t46.C0=t51.C1
                    Join Db70.dbo.CounterVaziat cv
                    	ON b.cod_vas=cv.MoshtarakinId
                    Where 
                    	((CAST(sh_pard1 AS bigint)/100000)-CAST((pard/1000)AS bigint)) NOT BETWEEN -10000 AND 10000 AND
	                    LEN(pard) > 4 AND
	                    LEN(TRIM(sh_pard1)) > 6 AND
	                    b.del = 0 AND
	                    b.cod_vas NOT IN (4,7,8) AND
	                    b.operator = '666' AND
	                    b.pard  >= 10000 AND
	                    b.date_bed > '1405/06/01' AND
                    	b.date_bed BETWEEN @FromDateJalali AND @ToDateJalali 
                    Order By date_bed desc";
        }
        private string GetCountAfterDateQuery(string dbName)
        {
            return $@"Select Count(1)
                    From [{dbName}].dbo.bed_bes
                    Where 
                    	radif = @CustomerNumber  AND
                        town = @ZoneId AND
                    	cod_vas NOT IN (4,7,8) AND
                    	type = 1 AND
                    	pri_date >= @ToDate ";
        }
    }
}
