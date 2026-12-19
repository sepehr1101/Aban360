namespace Aban360.OldCalcPool.Persistence.Features.Processing.Queries.Contracts
{
    public interface IVariabService
    {
        Task<decimal> GetAndRenew(int zoneId);
        Task<decimal[]> GetAndRenew(int zoneId, int count);
        Task<int> GetAndRenewRadif(int zoneId);
        Task<int> GetAndRenewRadif(int zoneId, System.Data.IDbConnection connection, System.Data.IDbTransaction transaction, CancellationToken cancellationToken);
        Task<decimal> GetAndRenewParvand(int zoneId, bool isAtlas);
        Task<decimal> RenewBrageMotamAndGet(int zoneId, bool isAtlas);
        Task<string> GetDateCheck(int zoneId);
    }
}
