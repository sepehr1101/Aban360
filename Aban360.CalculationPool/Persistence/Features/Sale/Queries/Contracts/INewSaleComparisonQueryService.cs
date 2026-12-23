using Aban360.CalculationPool.Domain.Features.Sale.Dto.Input;
using Aban360.CalculationPool.Domain.Features.Sale.Dto.Output;

namespace Aban360.CalculationPool.Persistence.Features.Sale.Queries.Contracts;

public interface INewSaleComparisonQueryService
{
    Task<IEnumerable<NewSaleArchivedItemDto>> Get(NewSaleComparisonInputDto input, CancellationToken cancellationToken);
}
