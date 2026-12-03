using Aban360.Common.Db.Dapper;
using Dapper;
using DNTPersianUtils.Core;
using Microsoft.Extensions.Configuration;

namespace Aban360.Common.Db.Services
{
    public interface IVariabOperationValidationService
    {
        Task<bool> IsOperationValid(int zoneId, string operationDate);
    }

    internal sealed class VariabService : AbstractBaseConnection, IVariabOperationValidationService
    {
        public VariabService(IConfiguration configuration) : base(configuration)
        {
        }

        public async Task<bool> IsOperationValid(int zoneId, string operationDate)
        {
            string dateCheck = await _sqlReportConnection.QuerySingleAsync<string>(GetCheckDate1(GetDbName(zoneId)), new { @zoneId });
            if (operationDate.CompareTo(dateCheck) <= 0)
            {
                return false;
            }
            string _40daysAgo = DateTime.Now.AddDays(-40).ToShortPersianDateString();
            if (operationDate.CompareTo(_40daysAgo) <= 0)
            {
                return false;
            }
            string today = DateTime.Now.ToShortPersianDateString();
            if (today.Substring(5, 2) != operationDate.Substring(5, 2))
            {
                //return false; //TODO: در صورتی که ماه متفاوت باشد اما دوره بسته نشده باشد موقتا گیر نده 1405/03/02 
            }
            return true;
        }

        private string GetCheckDate1(string dbName)
        {
            string query = @$"USE [{dbName}]
                            SELECT date_check FROM variab Where town=@zoneId";
            return query;
        }
    }
}
