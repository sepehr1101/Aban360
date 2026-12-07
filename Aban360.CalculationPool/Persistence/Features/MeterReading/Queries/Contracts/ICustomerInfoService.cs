using Aban360.CalculationPool.Domain.Features.MeterReading.Dtos.Commands;
using Aban360.OldCalcPool.Persistence.Features.Processing.Queries.Contracts;
using System.Data;

namespace Aban360.CalculationPool.Persistence.Features.MeterReading.Queries.Contracts
{
    public interface ICustomerInfoService : IBillGenerationBalanceQueryService
    {
        //Task<ZoneIdAndCustomerNumberGetDto> GetZoneIdAndCustomerNumber(string billId);
        //Task<CustomerInfoGetDto> Get(int zoneId, int customerNumber);
        Task<CustomersInfoGetDto> Get(int zoneId, ICollection<int> customerNumbers);
        Task<CustomersInfoGetDto> GetByBulkCopy(IDbConnection connection, IDbTransaction transaction, int zoneId, ICollection<int> customerNumbers);
        Task<CustomerGeneralInfoGetDto> Get(string billId);
    }
}
