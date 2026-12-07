using Aban360.Common.BaseEntities;
using Aban360.Common.Db.Dapper;
using Aban360.ReportPool.Domain.Base;
using Aban360.ReportPool.Domain.Features.BuiltIns.ServiceLinkTransaction.Inputs;
using Aban360.ReportPool.Domain.Features.BuiltIns.ServiceLinkTransaction.Outputs;
using Aban360.ReportPool.Persistence.Features.BuiltIns.ServiceLinkTransactions.Contracts;
using Dapper;
using DNTPersianUtils.Core;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.Configuration;
using System.Data;

namespace Aban360.ReportPool.Persistence.Features.BuiltIns.ServiceLinkTransactions.Implementations
{
    internal sealed class MeterLifeService : AbstractBaseConnection, IMeterLifeService
    {
        public MeterLifeService(IConfiguration configuration)
            : base(configuration)
        {
        }

        public async Task<ReportOutput<MeterLifeHeaderOutputDto, MeterLifeDataOutputDto>> Get(MeterLifeInputDto input)
        {
            string query = GetFromMeterLifeQuery();
            IEnumerable<MeterLifeDataOutputDto> data = await _sqlReportConnection.QueryAsync<MeterLifeDataOutputDto>(query, input);
            MeterLifeHeaderOutputDto header = new MeterLifeHeaderOutputDto()
            {
                FromLifeInDay = input.FromLifeInDay / 365 ?? 0,
                ToLifeInDay = input.ToLifeInDay / 365 ?? 0,

                ReportDateJalali = DateTime.Now.ToShortPersianDateString(),
                RecordCount = data.Count(),
                CustomerCount = data.Count(),
                Title = ReportLiterals.MeterLifeDetail,
            };
            if (data is not null && data.Count() > 0)
            {
                header.AverageLifeInDay = (int)data.Where(m => m.LifeInDay != -1).Average(m => m.LifeInDay);
                header.MaxLifeInDay = (int)data.Max(m => m.LifeInDay);
                header.MinLifeInDay = (int)data.Where(m => m.LifeInDay != -1).Min(m => m.LifeInDay);
                header.IncalculableCount = (int)data.Where(m => m.LifeInDay == -1).Count();
            }

            ReportOutput<MeterLifeHeaderOutputDto, MeterLifeDataOutputDto> result = new(ReportLiterals.MeterLifeDetail, header, data);
            return result;
        }
        public async Task<ReportOutput<MeterLifeSummaryHeaderOutputDto, MeterLifeSummaryDataOutputDto>> GetSummary(MeterLifeInputDto input)
        {
            string query = GetSummaryQuery();
            IEnumerable<MeterLifeSummaryDataOutputDto> data = await _sqlReportConnection.QueryAsync<MeterLifeSummaryDataOutputDto>(query, input);
            MeterLifeSummaryHeaderOutputDto header = new MeterLifeSummaryHeaderOutputDto()
            {
                FromLifeInDay = input.FromLifeInDay ?? 0,
                ToLifeInDay = input.ToLifeInDay ?? 0,

                ReportDateJalali = DateTime.Now.ToShortPersianDateString(),
                RecordCount = data.Count(),
                CustomerCount = data is not null && data.Count() > 0 ? data.Sum(m => m.CustomerCount) : 0,
                Title = ReportLiterals.MeterLifeDetail,
            };

            ReportOutput<MeterLifeSummaryHeaderOutputDto, MeterLifeSummaryDataOutputDto> result = new(ReportLiterals.MeterLifeSummary, header, data);
            return result;
        }
        public async Task<IEnumerable<MeterLifeCalculationOutputDto>> GetFromClient()
        {
            string query = GetFromClientTableQuery();
            IEnumerable<MeterLifeCalculationOutputDto> result = await _sqlReportConnection.QueryAsync<MeterLifeCalculationOutputDto>(query);

            return result;
        }
        public async Task ReplaceAll(IEnumerable<MeterLifeCalculationOutputDto> input)
        {
            using DataTable dataTable = GetDataTable(input);
            using SqlConnection sqlConnection = new(_sqlReportConnection.ConnectionString);
            await sqlConnection.OpenAsync();
            using SqlTransaction transaction = sqlConnection.BeginTransaction();
            using SqlBulkCopy bulkCopy = new(sqlConnection, SqlBulkCopyOptions.Default, transaction);
            bulkCopy.DestinationTableName = "[CustomerWarehouse].dbo.MeterLife";

            foreach (DataColumn column in dataTable.Columns)
            {
                bulkCopy.ColumnMappings.Add(column.ColumnName, column.ColumnName);
            }

            bulkCopy.BatchSize = 10000;
            bulkCopy.BulkCopyTimeout = 0;

            await sqlConnection.ExecuteAsync("TRUNCATE TABLE CustomerWarehouse.dbo.MeterLife;", transaction: transaction);
            await bulkCopy.WriteToServerAsync(dataTable);
            await transaction.CommitAsync();
        }
        private static DataTable GetDataTable(IEnumerable<MeterLifeCalculationOutputDto> input)
        {
            DataTable table = new();

            table.Columns.Add("ZoneId", typeof(int));
            table.Columns.Add("ZoneTitle", typeof(string));
            table.Columns.Add("CustomerNumber", typeof(string));
            table.Columns.Add("BillId", typeof(string));
            table.Columns.Add("BranchTypeId", typeof(int));
            table.Columns.Add("UsageId", typeof(int));
            table.Columns.Add("UsageTitle", typeof(string));
            table.Columns.Add("LifeInDay", typeof(int));
            table.Columns.Add("LifeText", typeof(string));
            table.Columns.Add("WaterDiameterId", typeof(int));
            table.Columns.Add("WaterDiameterTitle", typeof(string));
            table.Columns.Add(nameof(MeterLifeCalculationOutputDto.DomesticCount), typeof(int));
            table.Columns.Add(nameof(MeterLifeCalculationOutputDto.CommercialCount), typeof(int));
            table.Columns.Add(nameof(MeterLifeCalculationOutputDto.OtherCount), typeof(int));
            table.Columns.Add(nameof(MeterLifeCalculationOutputDto.ContractualCapacity), typeof(int));
            table.Columns.Add(nameof(MeterLifeCalculationOutputDto.Address), typeof(string));
            table.Columns.Add(nameof(MeterLifeCalculationOutputDto.ReadingNumber), typeof(string));
            table.Columns.Add(nameof(MeterLifeCalculationOutputDto.MobileNumber), typeof(string));
            table.Columns.Add(nameof(MeterLifeCalculationOutputDto.PhoneNumber), typeof(string));

            foreach (MeterLifeCalculationOutputDto x in input)
            {
                table.Rows.Add(
                    x.ZoneId, x.ZoneTitle,
                    x.CustomerNumber, x.BillId,
                    x.BranchTypeId, x.UsageId, x.UsageTitle,
                    x.LifeInDay, x.LifeText,
                    x.WaterDiameterId, x.WaterDiameterTitle,
                    x.DomesticCount, x.CommercialCount, x.OtherCount, x.ContractualCapacity,
                    x.Address, x.ReadingNumber, x.MobileNumber, x.PhoneNumber
                );
            }

            return table;
        }

        private static string GetFromClientTableQuery()
        {
            return @"SELECT 
                        c.ZoneId,
                        c.ZoneTitle,
                        c.CustomerNumber,
                        c.BillId,
                        c.UsageStateId AS BranchTypeId,
                        c.UsageId,
                        c.UsageTitle,
                        c.WaterInstallDate AS WaterInstallationDateJalali,
                        m.LatestChangeDateJalali,
						c.WaterDiameterId,
						c.WaterDiameterTitle,
                        c.DomesticCount,
                        c.CommercialCount,
                        c.OtherCount,
                        c.ContractCapacity AS ContractualCapacity,
                        TRIM(c.Address) AS Address,
                        TRIM(c.ReadingNumber) AS ReadingNumber,
                        TRIM(c.MobileNo) AS MobileNumber,
                        TRIM(c.PhoneNo) AS PhoneNumber
                    FROM CustomerWarehouse.dbo.Clients c
                    OUTER APPLY
                    (
                        SELECT TOP (1) ChangeDateJalali AS LatestChangeDateJalali
                        FROM CustomerWarehouse.dbo.MeterChange mc
                        WHERE mc.ZoneId = c.ZoneId
                          AND mc.CustomerNumber = c.CustomerNumber
                        ORDER BY mc.ChangeDateJalali DESC
                    ) m
                    WHERE
                        c.ToDayJalali IS NULL AND
                        c.DeletionStateId NOT IN (1,2)
                    ORDER BY m.LatestChangeDateJalali DESC;";
        }
        private string GetFromMeterLifeQuery()
        {
            return @"Select m.ZoneId, m.ZoneTitle, m.CustomerNumber, m.BillId, m.BranchTypeId,
                           m.UsageId, m.UsageTitle, m.LifeInDay, m.LifeText, m.WaterDiameterId, m.WaterDiameterTitle,
                           m.DomesticCount, m.CommercialCount, m.OtherCount, m.ContractualCapacity,
                           m.Address, m.ReadingNumber, m.MobileNumber, m.PhoneNumber
                    From CustomerWarehouse.dbo.MeterLife m
                    Where 
                    	m.ZoneId IN @zoneIds AND
                    	m.UsageId IN @usageIds AND
	                    (@FromLifeInDay IS NULL OR
	                    @ToLifeInDay IS NULL OR
	                   (m.LifeInDay>@FromLifeInDay and m.LifeInDay<=@toLifeInDay))
                    Order By m.ZoneTitle ASC";
        }
        private string GetSummaryQuery()
        {
            return @"Select
                    	MAX(t46.C2) AS RegionTitle,
                    	m.ZoneTitle,
	                    Count(m.ZoneTitle) as CustomerCount,
                    	Count(Case When m.LifeInDay<=1825 Then 1 Else null End) as LessThan5Year,
                    	Count(Case When m.LifeInDay>1825 AND m.LifeInDay<=3650 Then 1 Else null End) as Between5_10Year,
                    	Count(Case When m.LifeInDay>3650 AND m.LifeInDay<=5475 Then 1 Else null End) as Between10_15Year,
                    	Count(Case When m.LifeInDay>5475 AND m.LifeInDay<=7300 Then 1 Else null End) as Between15_20Year,
                    	Count(Case When m.LifeInDay>7300 AND m.LifeInDay<=9125 Then 1 Else null End) as Between20_25Year,
                    	Count(Case When m.LifeInDay>9125 AND m.LifeInDay<=10950 Then 1 Else null End) as Between25_30Year,
                    	Count(Case When m.LifeInDay>10950 AND m.LifeInDay<=12775 Then 1 Else null End) as Between30_35Year,
                    	Count(Case When m.LifeInDay>12775 AND m.LifeInDay<=14600 Then 1 Else null End) as Between35_40Year,
                    	Count(Case When m.LifeInDay>14600 AND m.LifeInDay<=16425 Then 1 Else null End) as Between40_45Year,
                        Count(Case When m.LifeInDay>16425 Then 1 Else null End) as MoreThan45Year,
                        SUM(CONVERT(bigint, ISNULL(m.DomesticCount, 0))) AS DomesticCount,
                        SUM(CONVERT(bigint, ISNULL(m.CommercialCount, 0))) AS CommercialCount,
                        SUM(CONVERT(bigint, ISNULL(m.OtherCount, 0))) AS OtherCount,
                        SUM(CONVERT(bigint, ISNULL(m.DomesticCount, 0))) +
                        SUM(CONVERT(bigint, ISNULL(m.CommercialCount, 0))) +
                        SUM(CONVERT(bigint, ISNULL(m.OtherCount, 0))) AS TotalUnit,
                        SUM(CONVERT(bigint, ISNULL(m.ContractualCapacity, 0))) AS ContractualCapacity
                    From CustomerWarehouse.dbo.MeterLife m
                    Join [Db70].dbo.T51 t51
                    	On t51.C0=m.ZoneId
                    Join [Db70].dbo.T46 t46
                    	On t51.C1=t46.C0
                    Where 
                       	ZoneId IN @zoneIds AND
                       	UsageId IN @usageIds AND
                        (@FromLifeInDay IS NULL OR
                        @ToLifeInDay IS NULL OR
                        (LifeInDay>@FromLifeInDay and LifeInDay<=@toLifeInDay))
                    GROUP By m.ZoneTitle";
        }
    }
}
