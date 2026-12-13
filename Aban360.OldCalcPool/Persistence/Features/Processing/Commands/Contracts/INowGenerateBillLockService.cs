using Aban360.OldCalcPool.Domain.Features.Processing.Dto.Queries.Output;
using System.Data;

namespace Aban360.OldCalcPool.Persistence.Features.Processing.Commands.Contracts;

public interface INowGenerateBillLockService
{
    Task<NowGenerateBillOutputDto> ExecuteAsync(string? billId,
        Func<IDbTransaction, Task<NowGenerateBillOutputDto>> issue, CancellationToken cancellationToken);
}
