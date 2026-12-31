using Aban360.ClaimPool.Persistence.Features.Request.Queries.Contracts;
using Aban360.Common.BaseEntities;
using Aban360.Common.Db.Dapper;
using Dapper;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.Configuration;

namespace Aban360.ClaimPool.Persistence.Features.Request.Queries.Implementations
{
    internal sealed class RequestStatusQueryService : AbstractBaseConnection, IRequestStatusQueryService
    {
        public RequestStatusQueryService(IConfiguration configuration)
            :base(configuration)
        {
        }

        public async Task<IEnumerable<SelectionDto>> GetIsKartable()
        {
            string query = GetIsKartablesQuery();
            IEnumerable<SelectionDto> result=await _sqlReportConnection.QueryAsync<SelectionDto>(query);
            return result;
        }
        public async Task<IEnumerable<NumericDictionary>> GetKartableStatusesAsync(CancellationToken cancellationToken)
        {
            const string query = """
                SELECT StatusID AS Id, COALESCE(NULLIF(SummaryDescription, N''), NULLIF([Description], N''), NextTitle) AS Title
                FROM AbAndFazelab.dbo.Status
                WHERE IsKartable = 1
                ORDER BY StatusID
                """;

            using SqlConnection connection = _sqlReportConnection;
            return await connection.QueryAsync<NumericDictionary>(new CommandDefinition(query, cancellationToken: cancellationToken));
        }

        private string GetIsKartablesQuery()
        {
            return @"Select 
                    	StatusID Id,
                    	NextTitle Title,
                    	0 IsSelected
                    From AbAndFazelab.dbo.Status
                    Where IsKartable=1";
        }
    }
}
