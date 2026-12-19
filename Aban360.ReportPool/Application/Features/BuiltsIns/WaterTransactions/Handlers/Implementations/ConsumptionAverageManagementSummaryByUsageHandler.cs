using Aban360.Common.BaseEntities;
using Aban360.Common.Exceptions;
using Aban360.Common.Caching;
using Aban360.Common.Extensions;
using Aban360.Common.Reporting;
using Aban360.ReportPool.Application.Features.BuiltsIns.WaterTransactions.Handlers.Contracts;
using Aban360.ReportPool.Domain.Base;
using Aban360.ReportPool.Domain.Features.BuiltIns.WaterTransactions.Inputs;
using Aban360.ReportPool.Domain.Features.BuiltIns.WaterTransactions.Outputs;
using Aban360.ReportPool.Persistence.Features.BuiltIns.WaterTransactions.Contracts;
using FluentValidation;
using DNTPersianUtils.Core;

namespace Aban360.ReportPool.Application.Features.BuiltsIns.WaterTransactions.Handlers.Implementations
{
    [ReportCategory(ReportCategory.Statistical)]
    internal sealed class ConsumptionAverageManagementSummaryByUsageHandler : IConsumptionAverageManagementSummaryByUsageHandler
    {
        private readonly IConsumptionAverageManagementSummaryByUsageQueryService _consumptionAverageManagerQueryService;
        private readonly IValidator<ConsumptionAverageManagementInputDto> _managementValidator;
        private readonly IValidator<ConsumptionAverageManagementSummrayInputDto> _summaryValidator;
        private readonly ReportQueryCache _cache;
        public ConsumptionAverageManagementSummaryByUsageHandler(
            IConsumptionAverageManagementSummaryByUsageQueryService consumptionAverageManagerQueryService,
            IValidator<ConsumptionAverageManagementInputDto> managementValidator,
            IValidator<ConsumptionAverageManagementSummrayInputDto> summaryValidator,
            ReportQueryCache cache)
        {
            _consumptionAverageManagerQueryService = consumptionAverageManagerQueryService;
            _consumptionAverageManagerQueryService.NotNull(nameof(consumptionAverageManagerQueryService));

            _managementValidator = managementValidator;
            _managementValidator.NotNull(nameof(managementValidator));

            _summaryValidator = summaryValidator;
            _summaryValidator.NotNull(nameof(summaryValidator));
            _cache = cache;
        }

        public async Task<ReportOutput<ConsumptionAverageManagementHeaderOutputDto, ConsumptionAverageManagementSummaryDataOutputDto>> Handle(ConsumptionAverageManagementInputDto input, CancellationToken cancellationToken)
        {
            var validationResult = await _managementValidator.ValidateAsync(input, cancellationToken);
            if (!validationResult.IsValid)
            {
                var message = string.Join(", ", validationResult.Errors.Select(x => x.ErrorMessage));
                throw new CustomValidationException(message);
            }

            ReportOutput<ConsumptionAverageManagementHeaderOutputDto, ConsumptionAverageManagementSummaryDataOutputDto> result = await _cache.GetOrCreateAsync(
                typeof(ConsumptionAverageManagementSummaryByUsageHandler), input,
                (request, _) => _consumptionAverageManagerQueryService.Get(request, ReportLiterals.UsageTitle), cancellationToken);

            return new(result.Title,
                result.ReportHeader with { ReportDateJalali = DateTime.Now.ToShortPersianDateString() },
                result.ReportData.Select(row => row with { }).ToArray());
        }

        public async Task<ReportOutput<QuarterDto, KeyValueDto>> HandleSummary(ConsumptionAverageManagementSummrayInputDto input, CancellationToken cancellationToken)
        {
            var validationResult = await _summaryValidator.ValidateAsync(input, cancellationToken);
            if (!validationResult.IsValid)
            {
                var message = string.Join(", ", validationResult.Errors.Select(x => x.ErrorMessage));
                throw new CustomValidationException(message);
            }

            ReportOutput<QuarterDto, KeyValueDto> result = await _cache.GetOrCreateAsync(
                typeof(ConsumptionAverageManagementSummaryByUsageHandler), input, CalculateSummaryAsync, cancellationToken);
            return new(result.Title,
                result.ReportHeader with { ReportDateJalali = DateTime.Now.ToShortPersianDateString() },
                result.ReportData.Select(row => row with { }).ToArray());
        }

        private async Task<ReportOutput<QuarterDto, KeyValueDto>> CalculateSummaryAsync(ConsumptionAverageManagementSummrayInputDto input, CancellationToken cancellationToken)
        {
            IEnumerable<ConsumptionAverageManagementSummaryOutputDto> management = await _consumptionAverageManagerQueryService.Get(input);

            IEnumerable<KeyValueDto> usageGroupConsumptionAverage = management
                .GroupBy(m => m.UsageTitle)
                .Select(s => new KeyValueDto(s.Key, s.Average(a => a.ConsumptionAverage)))
                .ToList();

            string reportTitle = ReportLiterals.ConsumptionManagerSummary;
            int lessThanContOrOlgo = management.Count(m => m.ConsumptionAverage <= m.ContractualOrOlgo);
            int between1_2ContOrOlgo = management.Count(m => m.ConsumptionAverage > m.ContractualOrOlgo && m.ConsumptionAverage <= m.ContractualOrOlgo * 2);
            int between2_3ContOrOlgo = management.Count(m => m.ConsumptionAverage > m.ContractualOrOlgo * 2 && m.ConsumptionAverage <= m.ContractualOrOlgo * 3);
            int moreThanContOrOlgo = management.Count(m => m.ConsumptionAverage > m.ContractualOrOlgo * 3);
            QuarterDto consumptionQuarter = new(lessThanContOrOlgo, between1_2ContOrOlgo, between2_3ContOrOlgo, moreThanContOrOlgo, reportTitle);
            ReportOutput<QuarterDto, KeyValueDto> result = new(reportTitle, consumptionQuarter, usageGroupConsumptionAverage);
            return result;
        }
    }
}
