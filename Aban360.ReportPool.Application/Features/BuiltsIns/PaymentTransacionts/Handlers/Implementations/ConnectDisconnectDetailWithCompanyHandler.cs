using Aban360.ReportPool.Persistence.Features.BuiltIns.PaymentTransactions.Contracts;
using Aban360.Common.BaseEntities;
using Aban360.Common.Exceptions;
using Aban360.Common.Extensions;
using Aban360.ReportPool.Application.Features.BuiltsIns.PaymentTransacionts.Handlers.Contracts;
using Aban360.ReportPool.Domain.Base;
using Aban360.ReportPool.Domain.Features.BuiltIns.PaymentsTransactions.Inputs;
using Aban360.ReportPool.Domain.Features.BuiltIns.PaymentsTransactions.Outputs;
using FluentValidation;

namespace Aban360.ReportPool.Application.Features.BuiltsIns.PaymentTransacionts.Handlers.Implementations
{
    internal sealed class ConnectDisconnectDetailWithCompanyHandler : IConnectDisconnectDetailWithCompanyHandler
    {
        private readonly IConnectDisconnectReportQueryService _connectDisconnectQueryService;
        private readonly IValidator<ConnectDisconnectDetailInputDto> _validator;
        private string _title = ReportLiterals.ConnectDisconnectDetail;
        public ConnectDisconnectDetailWithCompanyHandler(
            IConnectDisconnectReportQueryService connectDisconnectQueryService,
            IValidator<ConnectDisconnectDetailInputDto> validator)
        {
            _connectDisconnectQueryService = connectDisconnectQueryService;
            _connectDisconnectQueryService.NotNull(nameof(connectDisconnectQueryService));

            _validator = validator;
            _validator.NotNull(nameof(validator));
        }

        public async Task<ReportOutput<ConnectDisconnectDetailHeaderOutputDto, ConnectDisconnectDetailByCompanyDataOutputDto>> Handle(ConnectDisconnectDetailInputDto inputDto, CancellationToken cancellationToken)
        {
            var validationResult = await _validator.ValidateAsync(inputDto, cancellationToken);
            if (!validationResult.IsValid)
            {
                var message = string.Join(", ", validationResult.Errors.Select(x => x.ErrorMessage));
                throw new CustomValidationException(message);
            }

            IEnumerable<ConnectDisconnectDetailByCompanyDataOutputDto> data = await _connectDisconnectQueryService.GetWithCompany(inputDto);
            ConnectDisconnectDetailHeaderOutputDto header = new()
            {
                FromDateJalali = inputDto.FromDateJalali,
                ToDateJalali = inputDto.ToDateJalali,
                Title = _title,
                RecordCount = data?.Count() ?? 0,
                CustomerCount = data?.Sum(d => d.Count) ?? 0,
            };
            return new ReportOutput<ConnectDisconnectDetailHeaderOutputDto, ConnectDisconnectDetailByCompanyDataOutputDto>(_title, header, data);
        }
    }
}
