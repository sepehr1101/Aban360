using Aban360.Common.BaseEntities;
using Aban360.Common.Caching;
using Aban360.Common.Reporting;
using DNTPersianUtils.Core;
using FluentValidation.Results;
using Aban360.Common.Exceptions;
using Aban360.Common.Extensions;
using Aban360.ReportPool.Application.Features.BuiltsIns.WaterTransactions.Handlers.Contracts;
using Aban360.ReportPool.Domain.Features.BuiltIns.WaterTransactions.Inputs;
using Aban360.ReportPool.Domain.Features.BuiltIns.WaterTransactions.Outputs;
using Aban360.ReportPool.Persistence.Features.BuiltIns.WaterTransactions.Contracts;
using FluentValidation;

namespace Aban360.ReportPool.Application.Features.BuiltsIns.WaterTransactions.Handlers.Implementations
{
    [ReportCategory(ReportCategory.Performance)]
    internal sealed class ReadingListDetailHandler : IReadingListDetailHandler
    {
        private readonly IReadingListDetailQueryService _readingListDetailQuery;
        private readonly IValidator<ReadingListDetailInputDto> _validator;
        private readonly ReportQueryCache _cache;
        public ReadingListDetailHandler(
            IReadingListDetailQueryService readingListDetailQuery,
            IValidator<ReadingListDetailInputDto> validator, ReportQueryCache cache)
        {
            _readingListDetailQuery = readingListDetailQuery;
            _readingListDetailQuery.NotNull(nameof(readingListDetailQuery));

            _validator = validator;
            _validator.NotNull(nameof(validator));
            _cache = cache;
        }

        public async Task<ReportOutput<ReadingListHeaderOutputDto, ReadingListDetailDataOutputDto>> Handle(ReadingListDetailInputDto input, CancellationToken cancellationToken)
        {
            ValidationResult validatioResult = await _validator.ValidateAsync(input, cancellationToken);
            if (!validatioResult.IsValid)
            {
                string message = string.Join(", ", validatioResult.Errors.Select(x => x.ErrorMessage));
                throw new CustomValidationException(message);
            }

            ReadingListDetailInputDto effectiveInput = input with
            {
                ZoneIds = input.ZoneIds.Distinct().Order().ToArray(),
                UsageIds = input.UsageIds is { Count: > 0 } ? input.UsageIds.Distinct().Order().ToArray() : null
            };
            ReportOutput<ReadingListHeaderOutputDto, ReadingListDetailDataOutputDto> result = await _cache.GetOrCreateAsync(
                typeof(ReadingListDetailHandler), effectiveInput, (request, _) => _readingListDetailQuery.GetInfo(request), cancellationToken);
            return new(result.Title,
                result.ReportHeader with { ReportDateJalali = DateTime.Now.ToShortPersianDateString() },
                result.ReportData.Select(row => row with { }).ToArray());
        }
    }
}
