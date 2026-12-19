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
    [ReportCategory(ReportCategory.Performance)]
    internal sealed class ReadingStatusStatementSummaryByUsageHandler : IReadingStatusStatementSummaryByUsageHandler
    {
        private readonly IReadingStatusStatementSummaryByUsageQueryService _readingStatusStatementSummaryByUsageQueryService;
        private readonly IValidator<ReadingStatusStatementInputDto> _validator;
        private readonly ReportQueryCache _cache;
        public ReadingStatusStatementSummaryByUsageHandler(
            IReadingStatusStatementSummaryByUsageQueryService readingStatusStatementSummaryByUsageQueryService,
            IValidator<ReadingStatusStatementInputDto> validator,
            ReportQueryCache cache)
        {
            _readingStatusStatementSummaryByUsageQueryService = readingStatusStatementSummaryByUsageQueryService;
            _readingStatusStatementSummaryByUsageQueryService.NotNull(nameof(readingStatusStatementSummaryByUsageQueryService));

            _validator = validator;
            _validator.NotNull(nameof(validator));
            _cache = cache;
        }

        public async Task<ReportOutput<ReadingStatusStatementHeaderOutputDto, ReadingStatusStatementSummaryDataOutputDto>> Handle(ReadingStatusStatementInputDto input, CancellationToken cancellationToken)
        {
            var validationResult = await _validator.ValidateAsync(input, cancellationToken);
            if (!validationResult.IsValid)
            {
                var message = string.Join(", ", validationResult.Errors.Select(x => x.ErrorMessage));
                throw new CustomValidationException(message);
            }

            ReportOutput<ReadingStatusStatementHeaderOutputDto, ReadingStatusStatementSummaryDataOutputDto> readingStatusStatementSummaryByUsage = await _cache.GetOrCreateAsync(
                typeof(ReadingStatusStatementSummaryByUsageHandler), input, (request, _) => _readingStatusStatementSummaryByUsageQueryService.GetInfo(request), cancellationToken);
            return new(readingStatusStatementSummaryByUsage.Title,
                readingStatusStatementSummaryByUsage.ReportHeader with { ReportDateJalali = DateTime.Now.ToShortPersianDateString() },
                readingStatusStatementSummaryByUsage.ReportData.Select(row => row with { }).ToArray());
        }
    }
}
