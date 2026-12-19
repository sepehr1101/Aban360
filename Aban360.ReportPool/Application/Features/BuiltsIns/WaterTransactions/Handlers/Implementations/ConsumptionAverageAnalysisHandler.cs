using Aban360.Common.BaseEntities;
using Aban360.Common.Exceptions;
using Aban360.Common.Caching;
using Aban360.Common.Extensions;
using Aban360.Common.Reporting;
using Aban360.ReportPool.Application.Features.BuiltsIns.WaterTransactions.Handlers.Contracts;
using Aban360.ReportPool.Domain.Features.BuiltIns.WaterTransactions.Inputs;
using Aban360.ReportPool.Domain.Features.BuiltIns.WaterTransactions.Outputs;
using Aban360.ReportPool.Persistence.Features.BuiltIns.WaterTransactions.Contracts;
using FluentValidation;
using DNTPersianUtils.Core;

namespace Aban360.ReportPool.Application.Features.BuiltsIns.WaterTransactions.Handlers.Implementations
{
    [ReportCategory(ReportCategory.Statistical)]
    internal sealed class ConsumptionAverageAnalysisHandler : IConsumptionAverageAnalysisHandler
    {
        private readonly IConsumptionAverageAnalysisQueryService _lowWorkingMeter;
        private readonly IValidator<ConsumptionAverageAnalysisInputDto> _validator;
        private readonly ReportQueryCache _cache;
        public ConsumptionAverageAnalysisHandler(
            IConsumptionAverageAnalysisQueryService lowWorkingMeter,
            IValidator<ConsumptionAverageAnalysisInputDto> validator,
            ReportQueryCache cache)
        {
            _lowWorkingMeter = lowWorkingMeter;
            _lowWorkingMeter.NotNull(nameof(lowWorkingMeter));

            _validator = validator;
            _validator.NotNull(nameof(validator));
            _cache = cache;
        }

        public async Task<ReportOutput<ConsumptionAverageAnalysisHeaderOutputDto, ConsumptionAverageAnalysisDataOutputDto>> Handle(ConsumptionAverageAnalysisInputDto input, CancellationToken cancellationToken)
        {
            var validationResult = await _validator.ValidateAsync(input, cancellationToken);
            if (!validationResult.IsValid)
            {
                var message = string.Join(", ", validationResult.Errors.Select(x => x.ErrorMessage));
                throw new CustomValidationException(message);
            }

            ReportOutput<ConsumptionAverageAnalysisHeaderOutputDto, ConsumptionAverageAnalysisDataOutputDto> result = await _cache.GetOrCreateAsync(
                typeof(ConsumptionAverageAnalysisHandler), input, (request, _) => _lowWorkingMeter.Get(request), cancellationToken);
            return new(result.Title,
                result.ReportHeader with { ReportDateJalali = DateTime.Now.ToShortPersianDateString(),
                    Values = result.ReportHeader.Values.Select(value => value with { }).ToArray() },
                result.ReportData.Select(row => row with { }).ToArray());
        }
    }
}
