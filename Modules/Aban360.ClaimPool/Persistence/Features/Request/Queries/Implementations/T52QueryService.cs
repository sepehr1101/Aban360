using Aban360.ClaimPool.Persistence.Constants.Literals;
using Aban360.ClaimPool.Persistence.Features.Request.Queries.Contracts;
using Aban360.Common.BaseEntities;
using Aban360.Common.Db.Dapper;
using Aban360.Common.Exceptions;
using Dapper;
using Microsoft.Extensions.Configuration;

namespace Aban360.ClaimPool.Persistence.Features.Request.Queries.Implementations
{
    internal sealed class T52QueryService : AbstractBaseConnection, IT52QueryService
    {
        public T52QueryService(IConfiguration configuration)
            : base(configuration)
        {
        }

        public async Task<string> Get(ZoneIdAndCustomerNumber input)
        {
            string query = GetByZoneIdAndCustomerNumberQuery();
            string? _3digitZoneId = await _sqlReportConnection.QueryFirstOrDefaultAsync<string>(query, input);
            if (string.IsNullOrWhiteSpace(_3digitZoneId))
            {
                throw new InvalidBillCommandException(ExceptionLiterals.NotFoundUniqueCode);
            }
            return _3digitZoneId;
        }
        public async Task<string> Get(int zoneId)
        {
            string query = GetFirstByZoneIdQuery();
            string? _3digitZoneId = await _sqlReportConnection.QueryFirstOrDefaultAsync<string>(query, new { zoneId});
            if (string.IsNullOrWhiteSpace(_3digitZoneId))
            {
                throw new InvalidBillCommandException(ExceptionLiterals.NotFoundUniqueCode);
            }
            return _3digitZoneId;
        }
        public async Task<string> GetForAssignment(ZoneIdAndCustomerNumber input, System.Data.IDbConnection connection, System.Data.IDbTransaction transaction, CancellationToken cancellationToken)
        {
            string?[] codes = (await connection.QueryAsync<string?>(new CommandDefinition(GetByZoneIdAndCustomerNumberQuery(), input, transaction, cancellationToken: cancellationToken))).ToArray();
            if (codes.Length != 1 || codes[0] is not string code || code.Trim().Length is < 1 or > 3 || !code.Trim().All(c => c >= '0' && c <= '9'))
                throw new InvalidBillCommandException("کد سه رقمی ناحیه برای ردیف تخصیصی معتبر و یکتا نیست.");
            return code.Trim().PadLeft(3, '0');
        }

        private string GetByZoneIdAndCustomerNumberQuery()
        {
            return @"Select C3 _3digitZoneId
                    From Db70.dbo.T52
                    Where 
                        C1=@ZoneId AND 
                        (@CustomerNumber Between C9 and C10)";
        }
        private string GetFirstByZoneIdQuery()
        {
            return @"Select Top 1 C3 _3digitZoneId
                    From Db70.dbo.T52
                    Where 
                        C1=@ZoneId";
        }
    }
}
