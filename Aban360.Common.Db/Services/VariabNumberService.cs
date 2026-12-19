using Aban360.Common.Db.Dapper;
using Aban360.Common.Literals;
using Aban360.Common.Exceptions;
using Aban360.OldCalcPool.Persistence.Features.Processing.Queries.Contracts;
using Dapper;
using Microsoft.Extensions.Configuration;

namespace Aban360.OldCalcPool.Persistence.Features.Processing.Queries.Implementations
{
    internal sealed class VariabNumberService : AbstractBaseConnection, IVariabService
    {
        const string _atlasDbName = "Atlas";
        public VariabNumberService(IConfiguration configuration)
            : base(configuration)
        {
        }

        public async Task<decimal> GetAndRenew(int zoneId)
        {
            decimal barge = await _sqlReportConnection.QuerySingleAsync<decimal>(GetBargeQuery(GetDbName(zoneId)), new { zoneId });
            await _sqlReportConnection.QuerySingleAsync<decimal>(GetBargeQuery(GetDbName(zoneId)), new { zoneId });
            await _sqlReportConnection.ExecuteAsync(IncreaseBarge(GetDbName(zoneId)), new { zoneId });
            return barge;
        }
        public async Task<decimal[]> GetAndRenew(int zoneId, int count)
        {
            decimal barge = await _sqlReportConnection.QuerySingleAsync<decimal>(GetBargeQuery(GetDbName(zoneId)), new { zoneId });
            await _sqlReportConnection.QuerySingleAsync<decimal>(GetBargeQuery(GetDbName(zoneId)), new { zoneId });
            await _sqlReportConnection.ExecuteAsync(IncreaseBarge(GetDbName(zoneId), count), new { zoneId });

            decimal[] range = new decimal[count];
            for (int i = 0; i < count; i++)
            {
                range[i] = barge + i;
            }

            return range;
        }
        public async Task<decimal> GetAndRenewParvand(int zoneId, bool isAtlas)
        {
            string dbName = isAtlas ? _atlasDbName : GetDbName(zoneId);
            decimal parvand = await _sqlReportConnection.QueryFirstOrDefaultAsync<decimal>(GetParvandQuery(dbName, isAtlas), new { zoneId });
            await _sqlReportConnection.ExecuteAsync(IncreaseParavand(dbName, isAtlas), new { zoneId });
            return parvand;
        }
        public async Task<decimal> RenewBrageMotamAndGet(int zoneId, bool isAtlas)
        {
            string dbName = isAtlas ? _atlasDbName : GetDbName(zoneId);
            decimal previousBargeMotam = await _sqlReportConnection.QueryFirstOrDefaultAsync<decimal>(GetBargeMotamQuery(dbName, isAtlas), new { zoneId });
            if (previousBargeMotam == 999)
            {
                await _sqlReportConnection.ExecuteAsync(SetZeroToBargeMotam(dbName, isAtlas), new { zoneId });
            }
            else
            {
                await _sqlReportConnection.ExecuteAsync(IncreaseBargeMotam(dbName, isAtlas), new { zoneId });
            }
            decimal bargeMotam = await _sqlReportConnection.QueryFirstOrDefaultAsync<decimal>(GetBargeMotamQuery(dbName, isAtlas), new { zoneId });
            return bargeMotam;
        }
        public async Task<int> GetAndRenewRadif(int zoneId, string dbName)
        {
            using Microsoft.Data.SqlClient.SqlConnection connection = _sqlReportConnection;
            await connection.OpenAsync();
            using System.Data.IDbTransaction transaction = connection.BeginTransaction(System.Data.IsolationLevel.Serializable);
            int radif = await GetAndRenewRadif(zoneId, connection, transaction, CancellationToken.None);
            transaction.Commit();
            return radif;
        }

        public async Task<int> GetAndRenewRadif(int zoneId, System.Data.IDbConnection connection, System.Data.IDbTransaction transaction, CancellationToken cancellationToken)
        {
            bool isRural = zoneId >= 140000;
            string dbName = isRural ? "Abfar" : GetDbName(zoneId);
            int counterZone = isRural ? 140000 : zoneId;
            string query = $@"DECLARE @Reserved TABLE (radif int);
                              IF (SELECT COUNT_BIG(*) FROM [{dbName}].dbo.variab WITH (UPDLOCK, HOLDLOCK) WHERE town = @counterZone) = 1
                              UPDATE [{dbName}].dbo.variab WITH (UPDLOCK, HOLDLOCK)
                              SET radif = radif + 1
                              OUTPUT DELETED.radif INTO @Reserved
                              WHERE town = @counterZone AND radif > 0 AND radif < 2147483647 AND radif = FLOOR(radif);
                              SELECT radif FROM @Reserved;";
            int[] reserved = (await connection.QueryAsync<int>(new CommandDefinition(query, new { counterZone }, transaction, cancellationToken: cancellationToken))).ToArray();
            if (reserved.Length != 1)
                throw new InvalidBillCommandException("شمارنده ردیف ناحیه نامعتبر است یا به‌صورت یکتا یافت نشد.");
            return reserved[0];
        }
        public async Task<string> GetDateCheck(int zoneId)
        {
            string dbName = GetDbName(zoneId);
            string query = GetDateCheckQuery(dbName);
            string? dateCheck = await _sqlReportConnection.QueryFirstOrDefaultAsync<string>(query, new { zoneId });
            if (string.IsNullOrWhiteSpace(dateCheck))
            {
                throw new InvalidDataException(ExceptionLiterals.InvalidDateCheckFormat);
            }
            return dateCheck;
        }

        private string GetBargeQuery(string dbName)
        {
            string query = $"USE [{dbName}] " +
                $"SELECT barge FROM variab Where town=@zoneId";
            return query;
        }
        private string IncreaseBarge(string dbName)
        {
            string query = $"USE [{dbName}] " +
                $"UPDATE variab SET barge=barge+1 Where town=@zoneId;";
            return query;
        }
        private string IncreaseBarge(string dbName, int count)
        {
            string query = $"USE [{dbName}] " +
                $"UPDATE variab SET barge=barge+{count}  Where town=@zoneId;";
            return query;
        }


        private string GetBargeMotamQuery(string dbName, bool isAtlas)
        {
            string zoneCondition = isAtlas ? string.Empty : " Where town=@zoneId";
            string query = $"USE [{dbName}] SELECT barg_motam FROM variab {zoneCondition} ;";
            return query;
        }
        private string GetParvandQuery(string dbName, bool isAtlas)
        {
            string zoneCondition = isAtlas ? string.Empty : " Where town=@zoneId";
            string query = $"USE [{dbName}] SELECT parvand FROM variab {zoneCondition} ;";
            return query;
        }
        private string IncreaseParavand(string dbName, bool isAtlas)
        {
            string zoneCondition = isAtlas ? string.Empty : " Where town=@zoneId";
            string query = $"USE [{dbName}] " +
               $"UPDATE variab SET parvand=parvand+1 {zoneCondition} ;";
            return query;
        }
        private string IncreaseBargeMotam(string dbName, bool isAtlas)
        {
            string zoneCondition = isAtlas ? string.Empty : " Where town=@zoneId";
            string query = $"USE [{dbName}] " +
               $"UPDATE variab SET barg_motam=barg_motam+1 {zoneCondition} ;";
            return query;
        }
        private string SetZeroToBargeMotam(string dbName, bool isAtlas)
        {
            string zoneCondition = isAtlas ? string.Empty : " Where town=@zoneId";
            string query = $"USE [{dbName}] " +
               $"UPDATE variab SET barg_motam=0 {zoneCondition} ;";
            return query;
        }

        private string GetDateCheckQuery(string dbName)
        {
            return $@"Select date_check
                    From [{dbName}].dbo.variab 
                    Where town=@zoneId";
        }
    }
}
