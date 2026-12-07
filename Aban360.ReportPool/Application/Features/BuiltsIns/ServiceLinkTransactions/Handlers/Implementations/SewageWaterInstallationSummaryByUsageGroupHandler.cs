using Aban360.Common.BaseEntities;
using Aban360.Common.Exceptions;
using Aban360.Common.Extensions;
using Aban360.ReportPool.Application.Features.BuiltsIns.ServiceLinkTransactions.Handlers.Contracts;
using Aban360.ReportPool.Domain.Features.BuiltIns.ServiceLinkTransaction.Inputs;
using Aban360.ReportPool.Domain.Features.BuiltIns.ServiceLinkTransaction.Outputs;
using Aban360.ReportPool.Persistence.Features.BuiltIns.ServiceLinkTransactions.Contracts;
using FluentValidation;

namespace Aban360.ReportPool.Application.Features.BuiltsIns.ServiceLinkTransactions.Handlers.Implementations
{
    internal sealed class SewageWaterInstallationSummaryByUsageGroupHandler : ISewageWaterInstallationSummaryByUsageGroupHandler
    {
        private readonly ISewageWaterInstallationSummaryByUsageGroupQueryService _sewageWaterInstallationSummaryByZoneAndUsageQuery;
        private readonly IValidator<SewageWaterInstallationByUsageGroupInputDto> _validator;
        public SewageWaterInstallationSummaryByUsageGroupHandler(
            ISewageWaterInstallationSummaryByUsageGroupQueryService sewageWaterInstallationSummaryByZoneAndUsageQuery,
            IValidator<SewageWaterInstallationByUsageGroupInputDto> validator)
        {
            _sewageWaterInstallationSummaryByZoneAndUsageQuery = sewageWaterInstallationSummaryByZoneAndUsageQuery;
            _sewageWaterInstallationSummaryByZoneAndUsageQuery.NotNull(nameof(sewageWaterInstallationSummaryByZoneAndUsageQuery));

            _validator = validator;
            _validator.NotNull(nameof(validator));
        }

        public async Task<ReportOutput<SewageWaterInstallationSummaryHeaderOutputDto, SewageWaterInstallationSummaryByUsageGroupDataOutputDto>> Handle(SewageWaterInstallationByUsageGroupInputDto input, CancellationToken cancellationToken)
        {
            var validatioResult = await _validator.ValidateAsync(input, cancellationToken);
            if (!validatioResult.IsValid)
            {
                var message = string.Join(", ", validatioResult.Errors.Select(x => x.ErrorMessage));
                throw new CustomValidationException(message);
            }

            var result = await _sewageWaterInstallationSummaryByZoneAndUsageQuery.Get(input);
            return result;
        }
    }
}
