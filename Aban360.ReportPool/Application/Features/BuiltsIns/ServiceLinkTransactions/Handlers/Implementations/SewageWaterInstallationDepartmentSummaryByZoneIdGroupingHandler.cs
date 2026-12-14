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
    internal sealed class SewageWaterInstallationDepartmentSummaryByZoneIdGroupingHandler : ISewageWaterInstallationDepartmentSummaryByZoneIdGroupingHandler
    {
        private readonly ISewageWaterInstallationDepartmentSummaryByZoneIdQueryService _sewageWaterInstallationDepartmentSummaryByZoneIdQuery;
        private readonly IValidator<SewageWaterInstallationInputDto> _validator;
        public SewageWaterInstallationDepartmentSummaryByZoneIdGroupingHandler(
            ISewageWaterInstallationDepartmentSummaryByZoneIdQueryService sewageWaterInstallationDepartmentSummaryByZoneIdQuery,
            IValidator<SewageWaterInstallationInputDto> validator)
        {
            _sewageWaterInstallationDepartmentSummaryByZoneIdQuery = sewageWaterInstallationDepartmentSummaryByZoneIdQuery;
            _sewageWaterInstallationDepartmentSummaryByZoneIdQuery.NotNull(nameof(sewageWaterInstallationDepartmentSummaryByZoneIdQuery));

            _validator = validator;
            _validator.NotNull(nameof(validator));
        }

        public async Task<ReportOutput<SewageWaterInstallationSummaryHeaderOutputDto, ReportOutput<SewageWaterInstallationSummaryByZoneIdDateOutputDto, SewageWaterInstallationSummaryByZoneIdDateOutputDto>>> Handle(SewageWaterInstallationInputDto input, CancellationToken cancellationToken)
        {
            var validatioResult = await _validator.ValidateAsync(input, cancellationToken);
            if (!validatioResult.IsValid)
            {
                var message = string.Join(", ", validatioResult.Errors.Select(x => x.ErrorMessage));
                throw new CustomValidationException(message);
            }

            var result = await _sewageWaterInstallationDepartmentSummaryByZoneIdQuery.Get(input);

            IEnumerable<ReportOutput<SewageWaterInstallationSummaryByZoneIdDateOutputDto, SewageWaterInstallationSummaryByZoneIdDateOutputDto>> dataGroup = result
                .ReportData
                .GroupBy(m => m.RegionTitle) // فقط بر اساس RegionId گروه‌بندی
                .Select(g => new ReportOutput<SewageWaterInstallationSummaryByZoneIdDateOutputDto, SewageWaterInstallationSummaryByZoneIdDateOutputDto>
                (
                    result.Title,
                    new SewageWaterInstallationSummaryByZoneIdDateOutputDto
                    {
                        ItemTitle = g.First().RegionTitle,
                        CustomerCount = g.Sum(x => x.CustomerCount),
                        TotalUnit = g.Sum(x => x.TotalUnit),
                        ContractualCapacity = g.Sum(x => x.ContractualCapacity),
                        UnSpecified = g.Sum(x => x.UnSpecified),
                        Field0_5 = g.Sum(x => x.Field0_5),
                        Field0_75 = g.Sum(x => x.Field0_75),
                        Field1 = g.Sum(x => x.Field1),
                        Field1_2 = g.Sum(x => x.Field1_2),
                        Field1_5 = g.Sum(x => x.Field1_5),
                        Field2 = g.Sum(x => x.Field2),
                        Field3 = g.Sum(x => x.Field3),
                        Field4 = g.Sum(x => x.Field4),
                        Field5 = g.Sum(x => x.Field5),
                        MoreThan6 = g.Sum(x => x.MoreThan6)
                    },
                    g.Select(v => new SewageWaterInstallationSummaryByZoneIdDateOutputDto
                    {
                        ItemTitle = v.ZoneTitle,
                        CustomerCount = v.CustomerCount,
                        TotalUnit = v.TotalUnit,
                        ContractualCapacity = v.ContractualCapacity,
                        UnSpecified = v.UnSpecified,
                        Field0_5 = v.Field0_5,
                        Field0_75 = v.Field0_75,
                        Field1 = v.Field1,
                        Field1_2 = v.Field1_2,
                        Field1_5 = v.Field1_5,
                        Field2 = v.Field2,
                        Field3 = v.Field3,
                        Field4 = v.Field4,
                        Field5 = v.Field5,
                        MoreThan6 = v.MoreThan6
                    })
                ))
                .ToList();


            ReportOutput<SewageWaterInstallationSummaryHeaderOutputDto, ReportOutput<SewageWaterInstallationSummaryByZoneIdDateOutputDto, SewageWaterInstallationSummaryByZoneIdDateOutputDto>> finalData = new(result.Title, result.ReportHeader, dataGroup);
            return finalData;
        }
        public async Task<ReportOutput<SewageWaterInstallationSummaryHeaderOutputDto, SewageWaterInstallationSummaryByZoneIdDateOutputDto>> HandleFlat(SewageWaterInstallationInputDto input, CancellationToken cancellationToken)
        {
            ReportOutput<SewageWaterInstallationSummaryHeaderOutputDto, ReportOutput<SewageWaterInstallationSummaryByZoneIdDateOutputDto, SewageWaterInstallationSummaryByZoneIdDateOutputDto>> result = await Handle(input, cancellationToken);

            ICollection<SewageWaterInstallationSummaryByZoneIdDateOutputDto> flatData = result
                .ReportData
                .SelectMany(f =>
                {
                    f.ReportHeader.IsFirstRow = true;
                    f.ReportData.Select(d => d.IsFirstRow = false);

                    return new[] { f.ReportHeader }.Concat(f.ReportData);
                }).ToList();

            ReportOutput<SewageWaterInstallationSummaryHeaderOutputDto, SewageWaterInstallationSummaryByZoneIdDateOutputDto> flatResult = new(result.Title, result.ReportHeader, flatData) { };
            return flatResult;
        }

    }
}
