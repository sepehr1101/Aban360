using Aban360.Common.BaseEntities;
using Aban360.OldCalcPool.Domain.Features.WaterReturn.Dto.Queries;

namespace Aban360.OldCalcPool.Application.Features.WaterReturn.Handlers.Queries.Contracts
{
    public interface IReturnBillGetHandler
    {
        Task<FlatReportOutput<ReturnBillHeaderOutputDto, ReturnBillOutputDto>> GetByConfirmedNumberAsync(int confirmedNumber, CancellationToken cancellationToken);
        Task<FlatReportOutput<ReturnBillHeaderOutputDto, ReturnBillOutputDto>> GetByBillIdAsync(int billId, CancellationToken cancellationToken);
    }
}
