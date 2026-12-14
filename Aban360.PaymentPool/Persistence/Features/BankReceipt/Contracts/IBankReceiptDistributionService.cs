using Aban360.PaymentPool.Domain.Features.BankReceipt.Dto;

namespace Aban360.PaymentPool.Persistence.Features.BankReceipt.Contracts
{
    public interface IBankReceiptDistributionService
    {
        Task<BankReceiptDistributionDto> DistributeAsync(Guid importId, Guid userId, CancellationToken cancellationToken);
    }
}
