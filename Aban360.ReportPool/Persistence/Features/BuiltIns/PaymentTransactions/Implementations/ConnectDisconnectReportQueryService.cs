using Aban360.Common.Db.Dapper;
using Aban360.ReportPool.Domain.Features.BuiltIns.PaymentsTransactions.Inputs;
using Aban360.ReportPool.Domain.Features.BuiltIns.PaymentsTransactions.Outputs;
using Aban360.ReportPool.Persistence.Features.BuiltIns.PaymentTransactions.Contracts;
using Dapper;
using Microsoft.Extensions.Configuration;

namespace Aban360.ReportPool.Persistence.Features.BuiltIns.PaymentTransactions.Implementations
{
    internal sealed class ConnectDisconnectReportQueryService : AbstractBaseConnection, IConnectDisconnectReportQueryService
    {
        public ConnectDisconnectReportQueryService(IConfiguration configuration)
            : base(configuration)
        {
        }

        public async Task<IEnumerable<ConnectDisconnectMainDataOutputDto>> Get(ConnectDisconnectMainInputDto inputDto)
        {
            string query = GetMainReportQuery(false, inputDto.IsRegisterDate);
            IEnumerable<ConnectDisconnectMainDataOutputDto> result = await _sqlReportConnection.QueryAsync<ConnectDisconnectMainDataOutputDto>(query, inputDto);
            return result;
        }
        public async Task<IEnumerable<ConnectDisconnectMainByCompanyDataOutputDto>> GetWithCompany(ConnectDisconnectMainInputDto inputDto)
        {
            string query = GetMainReportQuery(true, inputDto.IsRegisterDate);
            IEnumerable<ConnectDisconnectMainByCompanyDataOutputDto> result = await _sqlReportConnection.QueryAsync<ConnectDisconnectMainByCompanyDataOutputDto>(query, inputDto);
            return result;
        }
        public async Task<IEnumerable<ConnectDisconnectDetailDataOutputDto>> Get(ConnectDisconnectDetailInputDto inputDto)
        {
            string query = GetDetailReportQuery(false, inputDto.IsRegisterDate);
            IEnumerable<ConnectDisconnectDetailDataOutputDto> result = await _sqlReportConnection.QueryAsync<ConnectDisconnectDetailDataOutputDto>(query, inputDto);
            return result;
        }
        public async Task<IEnumerable<ConnectDisconnectDetailByCompanyDataOutputDto>> GetWithCompany(ConnectDisconnectDetailInputDto inputDto)
        {
            string query = GetDetailReportQuery(true, inputDto.IsRegisterDate);
            IEnumerable<ConnectDisconnectDetailByCompanyDataOutputDto> result = await _sqlReportConnection.QueryAsync<ConnectDisconnectDetailByCompanyDataOutputDto>(query, inputDto);
            return result;
        }
        public async Task<IEnumerable<ConnectDisconnectVeryDetailDataOutputDto>> Get(ConnectDisconnectVeryDetailInputDto input)
        {
            string query = GetByDateConditionQuery(input.IsRegisterDate);
            IEnumerable<ConnectDisconnectVeryDetailDataOutputDto> result = await _sqlReportConnection.QueryAsync<ConnectDisconnectVeryDetailDataOutputDto>(query, input);
            return result;
        }

        private string GetMainReportQuery(bool hasCompany, bool isRegisterDate)
        {
            string companyCondition = hasCompany ? " CompanyTitle, " : string.Empty;
            string datePropertyCondition = isRegisterDate ? " CommandDateTime " : " ResultDateTime ";

            return $@"Select 
                    	ZoneTitle,
                        {companyCondition}
                    	TypeTitle,
                    	COUNT(1) Count
                    From CustomerWarehouse.dbo.ConnectDisconnect
                    Where 
                    	ZoneId IN @ZoneIds AND
                    	FORMAT(CAST({datePropertyCondition} AS DATE),'yyyy/MM/dd','fa') BETWEEN @FromDateJalali AND @ToDateJalali
                    GROUP BY 
                    	ZoneTitle,
                        {companyCondition}
                    	TypeTitle
                    ORDER BY 
                        ZoneTitle,
                        {companyCondition}
                        TypeTitle";
        }
        private string GetDetailReportQuery(bool hasCompany, bool isRegisterDate)
        {
            string companyCondition = hasCompany ? " CompanyTitle, " : string.Empty;
            string datePropertyCondition = isRegisterDate ? " CommandDateTime " : " ResultDateTime ";
            return $@"Select 
                    	ZoneTitle,
                        {companyCondition}
                    	TypeTitle,
	                    CommandCauseTitle,
	                    ResultTitle,
                    	COUNT(1) Count
                    From CustomerWarehouse.dbo.ConnectDisconnect
                    Where 
                    	ZoneId = @ZoneId AND
                    	FORMAT(CAST({datePropertyCondition} AS DATE),'yyyy/MM/dd','fa') BETWEEN @FromDateJalali AND @ToDateJalali
                    GROUP BY 
                    	ZoneTitle,
                        {companyCondition}
                    	TypeTitle,
	                    CommandCauseTitle,
	                    ResultTitle
                    ORDER BY 
                        ZoneTitle,
                        {companyCondition}
                        TypeTitle,
	                    CommandCauseTitle,
	                    ResultTitle";
        }
        private string GetByDateConditionQuery(bool isRegisterDate)
        {
            string datePropertyCondition = isRegisterDate ? " CommandDateTime " : " ResultDateTime ";
            return $@"Select 
                    	Id,
                        TRIM(BillId) BillId ,
                    	ZoneId,
                    	ZoneTitle,
                    	WaterDebt,
                    	CommandDateTime,
                    	CommandBy,
                    	CommandCauseId,
                    	CommandCauseTitle,
                    	ResultDateTime,
                    	ResultBy,
                    	ResultId,
                    	ResultTitle,
                    	CompanyId,
                    	CompanyTitle,
                    	PersonnelId,
                    	PersonnelName,
                    	TypeId,
                    	TypeTitle, 
                    	JudicialNoticeId,
                    	RemovedBy,
                    	RemovedDateTime
                    From CustomerWarehouse.dbo.ConnectDisconnect
                    Where 
                    	ZoneId=@ZoneId AND
                    	FORMAT(CAST({datePropertyCondition} AS DATE),'yyyy/MM/dd','fa') BETWEEN @FromDateJalali AND @ToDateJalali ";
        }
    }
}
