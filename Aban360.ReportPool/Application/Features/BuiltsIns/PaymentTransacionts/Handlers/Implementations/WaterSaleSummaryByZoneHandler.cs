using Aban360.Common.BaseEntities;
using Aban360.Common.Exceptions;
using Aban360.Common.Caching;
using Aban360.Common.Extensions;
using Aban360.Common.Reporting;
using Aban360.ReportPool.Application.Features.BuiltsIns.PaymentTransacionts.Handlers.Contracts;
using Aban360.ReportPool.Domain.Features.BuiltIns.PaymentsTransactions.Inputs;
using Aban360.ReportPool.Domain.Features.BuiltIns.PaymentsTransactions.Outputs;
using Aban360.ReportPool.Persistence.Features.BuiltIns.PaymentTransactions.Contracts;
using FluentValidation;
using DNTPersianUtils.Core;

namespace Aban360.ReportPool.Application.Features.BuiltsIns.PaymentTransacionts.Handlers.Implementations
{
    [ReportCategory(ReportCategory.Financial)]
    internal sealed class WaterSaleSummaryByZoneHandler : IWaterSaleSummaryByZoneHandler
    {
        private readonly IWaterSaleSummaryByZoneQueryService _waterSaleSummaryByZoneQueryService;
        private readonly IValidator<WaterSaleSummaryByZoneInputDto> _validator;
        private readonly ReportQueryCache _cache;
        public WaterSaleSummaryByZoneHandler(
            IWaterSaleSummaryByZoneQueryService waterSaleSummaryByZoneQueryService,
            IValidator<WaterSaleSummaryByZoneInputDto> validator,
            ReportQueryCache cache)
        {
            _waterSaleSummaryByZoneQueryService = waterSaleSummaryByZoneQueryService;
            _waterSaleSummaryByZoneQueryService.NotNull(nameof(waterSaleSummaryByZoneQueryService));

            _validator = validator;
            _validator.NotNull(nameof(validator));
            _cache = cache;
        }

        public async Task<ReportOutput<WaterSaleSummaryByZoneHeaderOutputDto, WaterSaleSummaryByZoneDataOutputDto>> Handle(WaterSaleSummaryByZoneInputDto input, CancellationToken cancellationToken)
        {
            var validationResult = await _validator.ValidateAsync(input, cancellationToken);
            if (!validationResult.IsValid)
            {
                var message = string.Join(", ", validationResult.Errors.Select(x => x.ErrorMessage));
                throw new CustomValidationException(message);
            }

            ReportOutput<WaterSaleSummaryByZoneHeaderOutputDto, WaterSaleSummaryByZoneDataOutputDto> result = await _cache.GetOrCreateAsync(
                typeof(WaterSaleSummaryByZoneHandler), input, (request, _) => _waterSaleSummaryByZoneQueryService.Get(request), cancellationToken);
            return new(result.Title,
                result.ReportHeader with { ReportDateJalali = DateTime.Now.ToShortPersianDateString() },
                result.ReportData.Select(row => row with { }).ToArray());
        }
    }
}
