using Aban360.ClaimPool.Domain.Constants;
using Aban360.ClaimPool.Persistence.Constants.Literals;
using Aban360.ClaimPool.Persistence.Features.Land.Queries.Contracts;
using Aban360.Common.BaseEntities;
using Aban360.Common.Db.Dapper;
using Dapper;
using Microsoft.Extensions.Configuration;

namespace Aban360.ClaimPool.Persistence.Features.Land.Queries.Implementations
{
    internal sealed class T51QueryService : AbstractBaseConnection, IT51QueryService
    {
        public T51QueryService(IConfiguration configuration)
            : base(configuration)
        {
        }

        public async Task<IEnumerable<NumericDictionary>> Get()
        {
            string query = GetQuery();
            IEnumerable<NumericDictionary> result = await _sqlReportConnection.QueryAsync<NumericDictionary>(query);
            return result;
        }
        public async Task<IEnumerable<NumericDictionary>> Get(int regionId)
        {
            string query = GetByRegionIdQuery();
            IEnumerable<NumericDictionary> result = await _sqlReportConnection.QueryAsync<NumericDictionary>(query, new { regionId });
            return result;
        }
        public async Task<NumericDictionary> Get(int id, bool hasException)
        {
            string query = GetByIdQuery();
            NumericDictionary? result = await _sqlReportConnection.QueryFirstOrDefaultAsync<NumericDictionary>(query, new { id });
            if (result is null && hasException)
            {
                throw new InvalidDataException(ExceptionLiterals.InvalidZoneTitle);
            }
            return result is null ? new NumericDictionary(id, string.Empty) : result;
        }
        public async Task<string?> GetAddress(int id, bool hasException)
        {
            string query = GetAddressByIdQuery();
            string? result = await _sqlReportConnection.QueryFirstOrDefaultAsync<string>(query, new { id });
            return result;
        }
        public async Task<SewageStateEnum> GetSewageState(int zoneId, bool hasException)
        {
            string query = GetSewageStateByIdQuery();
            SewageStateEnum? result = await _sqlReportConnection.QueryFirstOrDefaultAsync<SewageStateEnum>(query, new { zoneId });
            if (result is null && hasException)
            {
                throw new InvalidDataException(ExceptionLiterals.InvalidZoneTitle);
            }
            return result.Value;
        }

        private string GetQuery()
        {
            return @"Select 
                    	C0 Id,
                    	C2 Title
                    From [Db70].dbo.T51";
        }
        private string GetByRegionIdQuery()
        {
            return @"Select 
                    	C0 Id,
                    	C2 Title
                    From [Db70].dbo.T51
                    Where C1=@RegionId";
        }
        private string GetByIdQuery()
        {
            return @"Select 
                    	C0 Id,
                    	C2 Title
                    From [Db70].dbo.T51
                    Where C0=@id";
        }
        private string GetAddressByIdQuery()
        {
            return @"Select ZoneAddress Address
                    From [Db70].dbo.T51
                    Where C0=@id";
        }
        private string GetSewageStateByIdQuery()
        {
            return @"Select SewageState
                    From [Db70].dbo.T51
                    Where C0=@ZoneId";
        }
    }
}
