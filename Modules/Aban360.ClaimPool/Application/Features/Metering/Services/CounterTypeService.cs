using Aban360.ClaimPool.Persistence.Features.Metering.Queries.Contracts;
using Aban360.Common.BaseEntities;
using Aban360.Common.Extensions;

namespace Aban360.ClaimPool.Application.Features.Metering.Services
{
    public interface ICounterTypeService
    {
        Task<NumericDictionary> GetSingleAsync(int id, CancellationToken cancellationToken);
        Task<IEnumerable<NumericDictionary>> GetAllAsync(CancellationToken cancellationToken);
    }
    internal sealed class CounterTypeService : ICounterTypeService
    {
        private readonly ICounterTypeQueryService _counterTypeQueryService;
        public CounterTypeService(ICounterTypeQueryService counterTypeQueryService)
        {
            _counterTypeQueryService = counterTypeQueryService;
            _counterTypeQueryService.NotNull(nameof(counterTypeQueryService));
        }

        public async Task<NumericDictionary> GetSingleAsync(int id, CancellationToken cancellationToken)
        {
            NumericDictionary counterType = await _counterTypeQueryService.Get(id, true);
            return counterType;
        }
        public async Task<IEnumerable<NumericDictionary>> GetAllAsync(CancellationToken cancellationToken)
        {
            IEnumerable<NumericDictionary> counterTypes = await _counterTypeQueryService.Get();
            return counterTypes;
        }
    }
}
