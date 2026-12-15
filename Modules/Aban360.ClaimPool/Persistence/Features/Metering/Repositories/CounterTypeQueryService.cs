using Aban360.ClaimPool.Persistence.Constants.Literals;
using Aban360.ClaimPool.Persistence.Features.Metering.Queries.Contracts;
using Aban360.Common.BaseEntities;
using Aban360.Common.Db.Dapper;
using Dapper;
using Microsoft.Extensions.Configuration;

namespace Aban360.ClaimPool.Persistence.Features.Metering.Repositories
{
    internal sealed class CounterTypeQueryService : AbstractBaseConnection, ICounterTypeQueryService
    {
        public CounterTypeQueryService(IConfiguration configuration) : base(configuration)
        {
        }

        public async Task<IEnumerable<NumericDictionary>> Get()
        {
            string query = GetQuery();
            IEnumerable<NumericDictionary> result = await _sqlReportConnection.QueryAsync<NumericDictionary>(query);
            return result;
        }

        public async Task<NumericDictionary> Get(int id,bool hasException)
        {
            string query = GetByIdQuery();
            NumericDictionary? result = await _sqlReportConnection.QueryFirstOrDefaultAsync<NumericDictionary>(query, new { id });
            if (result is null && hasException)
            {
                throw new InvalidDataException(ExceptionLiterals.InvalidId);
            }
            return result;
        }
        private string GetQuery()
        {
            return @"Select 
                    	 Id,
                    	 Title
                    From [Db70].dbo.CounterType";
        }
        private string GetByIdQuery()
        {
            return @"Select 
                    	 Id,
                    	 Title
                    From [Db70].dbo.CounterType
                    Where Id=@id";
        }

    }
}
