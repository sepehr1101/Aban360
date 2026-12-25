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
    [ReportCategory(ReportCategory.Financial)]
    internal sealed class WaterIncomeAndConsumptionSummaryByUsageGroupHandler : IWaterIncomeAndConsumptionSummaryByUsageGroupHandler
    {
        private readonly IWaterIncomeAndConsumptionSummaryByUsageGroupQueryService _waterIncomeAndConsumptionSummaryQueryService;
        private readonly IValidator<WaterIncomeAndConsumptionSummaryByUsageGroupInputDto> _validator;
        private readonly ReportQueryCache _cache;
        public WaterIncomeAndConsumptionSummaryByUsageGroupHandler(
            IWaterIncomeAndConsumptionSummaryByUsageGroupQueryService waterIncomeAndConsumptionSummaryQueryService,
            IValidator<WaterIncomeAndConsumptionSummaryByUsageGroupInputDto> validator,
            ReportQueryCache cache)
        {
            _waterIncomeAndConsumptionSummaryQueryService = waterIncomeAndConsumptionSummaryQueryService;
            _waterIncomeAndConsumptionSummaryQueryService.NotNull(nameof(waterIncomeAndConsumptionSummaryQueryService));

            _validator = validator;
            _validator.NotNull(nameof(validator));
            _cache = cache;
        }

        public async Task<ReportOutput<WaterIncomeAndConsumptionSummaryHeaderOutputDto, WaterIncomeAndConsumptionSummaryDataOutputDto>> Handle(WaterIncomeAndConsumptionSummaryByUsageGroupInputDto input, CancellationToken cancellationToken)
        {
            var validationResult = await _validator.ValidateAsync(input, cancellationToken);
            if (!validationResult.IsValid)
            {
                var message = string.Join(", ", validationResult.Errors.Select(x => x.ErrorMessage));
                throw new CustomValidationException(message);
            }

            ReportOutput<WaterIncomeAndConsumptionSummaryHeaderOutputDto, WaterIncomeAndConsumptionSummaryDataOutputDto> waterIncomeAndConsumptionSummary = await _cache.GetOrCreateAsync(
                typeof(WaterIncomeAndConsumptionSummaryByUsageGroupHandler), input, (request, _) => _waterIncomeAndConsumptionSummaryQueryService.Get(request), cancellationToken);
            return new(waterIncomeAndConsumptionSummary.Title,
                waterIncomeAndConsumptionSummary.ReportHeader with { ReportDateJalali = DateTime.Now.ToShortPersianDateString() },
                waterIncomeAndConsumptionSummary.ReportData.Select(row => row with { }).ToArray());
        }
    }
}
