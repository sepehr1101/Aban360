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
    internal sealed class WaterIncomeDiscountSummaryHandler : IWaterIncomeDiscountSummaryHandler
    {
        private readonly IWaterIncomeDiscountSummaryQueryService _waterIncomeDiscountSummaryQueryService;
        private readonly IValidator<WaterIncomeDiscountSummaryInputDto> _validator;
        private readonly ReportQueryCache _cache;
        public WaterIncomeDiscountSummaryHandler(
            IWaterIncomeDiscountSummaryQueryService waterIncomeDiscountSummaryQueryService,
            IValidator<WaterIncomeDiscountSummaryInputDto> validator,
            ReportQueryCache cache)
        {
            _waterIncomeDiscountSummaryQueryService = waterIncomeDiscountSummaryQueryService;
            _waterIncomeDiscountSummaryQueryService.NotNull(nameof(waterIncomeDiscountSummaryQueryService));

            _validator = validator;
            _validator.NotNull(nameof(validator));
            _cache = cache;
        }

        public async Task<ReportOutput<WaterIncomeDiscountSummaryHeaderOutputDto, WaterIncomeDiscountSummaryDataOutputDto>> Handle(WaterIncomeDiscountSummaryInputDto input, CancellationToken cancellationToken)
        {
            var validationResult = await _validator.ValidateAsync(input, cancellationToken);
            if (!validationResult.IsValid)
            {
                var message = string.Join(", ", validationResult.Errors.Select(x => x.ErrorMessage));
                throw new CustomValidationException(message);
            }

            ReportOutput<WaterIncomeDiscountSummaryHeaderOutputDto, WaterIncomeDiscountSummaryDataOutputDto> waterIncomeDiscountSummary = await _cache.GetOrCreateAsync(
                typeof(WaterIncomeDiscountSummaryHandler), input, (request, _) => _waterIncomeDiscountSummaryQueryService.Get(request), cancellationToken);
            return new(waterIncomeDiscountSummary.Title,
                waterIncomeDiscountSummary.ReportHeader with { ReportDateJalali = DateTime.Now.ToShortPersianDateString() },
                waterIncomeDiscountSummary.ReportData.Select(row => row with { }).ToArray());
        }
    }
}
