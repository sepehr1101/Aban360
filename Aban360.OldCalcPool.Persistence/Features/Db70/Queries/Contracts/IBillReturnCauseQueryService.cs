using Aban360.Common.BaseEntities;
using Aban360.OldCalcPool.Domain.Features.Db70.Dto.Commands;
using Aban360.OldCalcPool.Domain.Features.Db70.Dto.Queries;

namespace Aban360.OldCalcPool.Persistence.Features.Db70.Queries.Contracts
{
    public interface IBillReturnCauseQueryService
    {
        Task<BillReturnCauseGetDto> Get(SearchShortInputDto input);
        Task<bool> IsPositiveConsumption(int returnCauseId);
        Task<IEnumerable<BillReturnCauseGetDto>> Get();
        Task<IEnumerable<BillReturnCauseGetDto>> GetLastMeterValid();
        Task<IEnumerable<NumericDictionary>> Get(bool isLastMeterValid);
        Task<IEnumerable<NumericDictionary>> GetByDictionary();
    }
}
