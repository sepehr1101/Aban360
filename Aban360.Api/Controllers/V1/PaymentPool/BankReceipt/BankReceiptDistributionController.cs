using Aban360.PaymentPool.Persistence.Features.BankReceipt.Contracts;
using Microsoft.AspNetCore.Mvc;

namespace Aban360.Api.Controllers.V1.PaymentPool.BankReceipt
{
    [Route("v1/bank-receipt")]
    public sealed class BankReceiptDistributionController(IBankReceiptDistributionService distributionService) : BaseController
    {
        [HttpPost("{id:guid}/distribute")]
        public async Task<IActionResult> Distribute(Guid id, CancellationToken cancellationToken) =>
            Ok(await distributionService.DistributeAsync(id, CurrentUser.UserId, cancellationToken));
    }
}
