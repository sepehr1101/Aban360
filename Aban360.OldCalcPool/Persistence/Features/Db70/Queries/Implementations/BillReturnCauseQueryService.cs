using Aban360.Common.BaseEntities;
using Aban360.Common.Db.Dapper;
using Aban360.OldCalcPool.Domain.Features.Db70.Dto.Commands;
using Aban360.OldCalcPool.Domain.Features.Db70.Dto.Queries;
using Aban360.OldCalcPool.Persistence.Features.Db70.Queries.Contracts;
using Dapper;
using Microsoft.Extensions.Configuration;

namespace Aban360.OldCalcPool.Persistence.Features.Db70.Queries.Implementations
{
    internal sealed class BillReturnCauseQueryService : AbstractBaseConnection, IBillReturnCauseQueryService
    {
        public BillReturnCauseQueryService(IConfiguration configuration)
            : base(configuration)
        {
        }

        public async Task<BillReturnCauseGetDto> Get(SearchShortInputDto input)
        {
            string query = GetSingleQuery();
            BillReturnCauseGetDto result = await _sqlReportConnection.QueryFirstOrDefaultAsync<BillReturnCauseGetDto>(query, input);

            return result;
        }

        public async Task<bool> IsPositiveConsumption(int returnCauseId)
        {
            const string query = """
                SELECT TOP (1) HasConsumption
                FROM [Db70].dbo.BillReturnCause
                WHERE Code = @returnCauseId AND RemoveDateTime IS NULL
                ORDER BY Id DESC
                """;
            using System.Data.IDbConnection connection = _sqlReportConnection;
            bool? isPositiveConsumption = await connection.QuerySingleOrDefaultAsync<bool?>(query, new { returnCauseId });
            return isPositiveConsumption ?? true;
        }

        public async Task<IEnumerable<BillReturnCauseGetDto>> Get()
        {
            string query = GetAllQuery();
            IEnumerable<BillReturnCauseGetDto> result = await _sqlReportConnection.QueryAsync<BillReturnCauseGetDto>(query, null);

            return result;
        }
        public async Task<IEnumerable<BillReturnCauseGetDto>> GetLastMeterValid()
        {
            string query = GetLastMeterValidQuery();
            IEnumerable<BillReturnCauseGetDto> result = await _sqlReportConnection.QueryAsync<BillReturnCauseGetDto>(query, null);

            return result;
        }
        public async Task<IEnumerable<NumericDictionary>> Get(bool isLastMeterValid)
        {
            string query = GetLastMeterByDictionaryQuery();
            IEnumerable<NumericDictionary> result = await _sqlReportConnection.QueryAsync<NumericDictionary>(query, new { isLastMeterValid });

            return result;
        }
        public async Task<IEnumerable<NumericDictionary>> GetByDictionary()
        {
            string query = GetAllQueryByDictionary();
            IEnumerable<NumericDictionary> result = await _sqlReportConnection.QueryAsync<NumericDictionary>(query, null);

            return result;
        }

        private string GetSingleQuery()
        {
            return @"Select 
                        Id,
                        Code,
                        Title,
                        IsInList,
                        IsLastMeterValid,
                        IsPartial,
<<<<<<< HEAD
                        HasConsumption
=======
                        HasConsumption AS IsPositiveConsumption
>>>>>>> c068fc72926bedd2fa0a14e31a812819b6bcac4b
                    From [Db70].dbo.BillReturnCause
                    Where 
                        RemoveDateTime IS NULL AND    
                        Id=@Id";
        }
        private string GetAllQuery()
        {
            return @"Select 
                        Id,
                        Code,
                        Title,
                        IsInList,
                        IsLastMeterValid,
                        IsPartial,
<<<<<<< HEAD
                        HasConsumption
=======
                        HasConsumption AS IsPositiveConsumption
>>>>>>> c068fc72926bedd2fa0a14e31a812819b6bcac4b
                    From [Db70].dbo.BillReturnCause
                    Where 
                        RemoveDateTime IS NULL AND
                        IsInList=1";
        }
        private string GetLastMeterValidQuery()
        {
            return @"Select 
                        Id,
                        Code,
                        Title,
                        IsInList,
                        IsLastMeterValid,
                        IsPartial,
<<<<<<< HEAD
                        HasConsumption
=======
                        HasConsumption AS IsPositiveConsumption
>>>>>>> c068fc72926bedd2fa0a14e31a812819b6bcac4b
                    From [Db70].dbo.BillReturnCause
                    Where 
                        RemoveDateTime IS NULL AND
                        IsLastMeterValid = 1";
        }
        private string GetLastMeterByDictionaryQuery()
        {
            return @"Select 
                        Code Id,
                        Title
                    From [Db70].dbo.BillReturnCause
                    Where 
                        RemoveDateTime IS NULL AND
                        IsLastMeterValid = @IsLastMeterValid";
        }
        private string GetAllQueryByDictionary()
        {
            return @"Select 
                        Code Id,
                        Title
                    From [Db70].dbo.BillReturnCause
                    Where
                        RemoveDateTime IS NULL /*AND
                        IsInList=1*/";
        }
    }
}
