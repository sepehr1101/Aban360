using Aban360.Common.BaseEntities;
using Aban360.OldCalcPool.Domain.Features.Processing.Dto.Queries.Output;
using Aban360.OldCalcPools.Domain.Features.WaterReturn.Dto.Queries;

namespace Aban360.OldCalcPools.Persistence.Features.WaterReturn.Queries.Contracts
{
    public interface IRepairQueryService
    {
        Task<RepairGetDto> Get(int id);
        Task<RepairGetDto> Get(ZoneIdAndCustomerNumber inputDto, int id, bool hasException);
        Task<RepairGetDto> GetByConfirmNumber(int confirmedNumber);
        Task<IEnumerable<RepairGetDto>> Get(string billId);
        Task<int> GetRepairCount(ZoneIdAndCustomerNumberOutputDto input, int jalaseNumber);
        Task<RepairedOutputDto?> GetRepairDateValidate(RepairDateValidateDto input);
        Task<RepairGetDto> Get(RepairByMainInfoGetDto input);
    }
}