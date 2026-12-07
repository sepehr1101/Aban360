using Aban360.Common.BaseEntities;
using Aban360.Common.Db.Dapper;
using Aban360.Common.Db.Services.Dtos;
using Dapper;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.Configuration;

namespace Aban360.Common.Db.Services
{
    public interface IPreviousMeterReadingQueryService
    {
        Task<PreviousMeterReadingDto?> GetPreviousDateAndNumber(ZoneIdAndCustomerNumber input);
    }

    internal sealed class PreviousMeterReadingQueryService : AbstractBaseConnection, IPreviousMeterReadingQueryService
    {
        public PreviousMeterReadingQueryService(IConfiguration configuration) : base(configuration)
        {
        }

        public async Task<PreviousMeterReadingDto?> GetPreviousDateAndNumber(ZoneIdAndCustomerNumber input)
        {
            string dbName = GetDbName(input.ZoneId);
            await using SqlConnection connection = _sqlReportConnection;
            IEnumerable<int> validReturnCause = await connection.QueryAsync<int>(PreviousMeterReadingSql.ValidReturnCauses);
            string query = PreviousMeterReadingSql.GetPreviousMeterDateAndNumberQuery(dbName);
            return await connection.QueryFirstOrDefaultAsync<PreviousMeterReadingDto>(
                query, new { input.ZoneId, input.CustomerNumber, validReturnCause });
        }
    }
}
