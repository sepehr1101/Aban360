using Aban360.Common.BaseEntities;
using Aban360.Common.Exceptions;
using Aban360.Common.Extensions;
using Aban360.ReportPool.Application.Features.BuiltsIns.Sms.Handlers.Contracts;
using Aban360.ReportPool.Domain.Features.BuiltIns.Sms.Inputs;
using Aban360.ReportPool.Domain.Features.BuiltIns.Sms.Outputs;
using Aban360.ReportPool.Persistence.Features.BuiltIns.Sms.Contracts;
using FluentValidation;
using FluentValidation.Results;
using Microsoft.Extensions.Logging;
using System.Globalization;
using System.Text.Json;

namespace Aban360.ReportPool.Application.Features.BuiltsIns.Sms.Handlers.Implementations
{
    internal sealed class SendSmsToMobileHandler : ISendSmsToMobileHandler
    {
        private readonly ISendSmsToMobileQueryService _sendSmsToMobileQueryService;
        private readonly ISmsHubHistoryClient _smsHubHistoryClient;
        private readonly IValidator<SendSmsToMobileInputDto> _validator;
        private readonly ILogger<SendSmsToMobileHandler> _logger;
        public SendSmsToMobileHandler(
            ISendSmsToMobileQueryService sendSmsToMobileQueryService,
            ISmsHubHistoryClient smsHubHistoryClient,
            IValidator<SendSmsToMobileInputDto> validator,
            ILogger<SendSmsToMobileHandler> logger)
        {
            _sendSmsToMobileQueryService = sendSmsToMobileQueryService;
            _sendSmsToMobileQueryService.NotNull(nameof(sendSmsToMobileQueryService));
            _smsHubHistoryClient = smsHubHistoryClient;

            _validator = validator;
            _validator.NotNull(nameof(validator));
            _logger = logger;
        }

        public async Task<ReportOutput<SendSmsToMobileHeaderOutputDto, SendSmsToMobileDataOutputDto>> Handle(SendSmsToMobileInputDto input, CancellationToken cancellationToken)
        {
            ValidationResult validationResult = await _validator.ValidateAsync(input, cancellationToken);
            if (!validationResult.IsValid)
            {
                string message = string.Join(", ", validationResult.Errors.Select(x => x.ErrorMessage));
                throw new CustomValidationException(message);
            }

            Task<ReportOutput<SendSmsToMobileHeaderOutputDto, SendSmsToMobileDataOutputDto>> legacyTask =
                _sendSmsToMobileQueryService.Get(input);
            Task<IReadOnlyList<SendSmsToMobileDataOutputDto>?> smsHubTask = TryGetSmsHubMessages(input, cancellationToken);
            await Task.WhenAll(legacyTask, smsHubTask);

            ReportOutput<SendSmsToMobileHeaderOutputDto, SendSmsToMobileDataOutputDto> legacy = await legacyTask;
            IReadOnlyList<SendSmsToMobileDataOutputDto>? smsHubMessages = await smsHubTask;
            cancellationToken.ThrowIfCancellationRequested();
            if (smsHubMessages is null)
                return new(legacy.Title, legacy.ReportHeader with { IsPartial = true }, legacy.ReportData);

            SendSmsToMobileDataOutputDto[] messages = legacy.ReportData
                .Concat(smsHubMessages)
                .OrderByDescending(message => message.SendDate, StringComparer.Ordinal)
                .ThenByDescending(message => TimeOnly.TryParse(message.SendTime, CultureInfo.InvariantCulture, out TimeOnly time)
                    ? time : TimeOnly.MinValue)
                .ToArray();
            SendSmsToMobileHeaderOutputDto header = legacy.ReportHeader with
            {
                RecordCount = messages.Length,
                CustomerCount = messages.Length
            };
            return new(legacy.Title, header, messages);
        }

        private async Task<IReadOnlyList<SendSmsToMobileDataOutputDto>?> TryGetSmsHubMessages(
            SendSmsToMobileInputDto input, CancellationToken cancellationToken)
        {
            using CancellationTokenSource timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            timeout.CancelAfter(TimeSpan.FromSeconds(20));
            try
            {
                return await _smsHubHistoryClient.Get(input, timeout.Token);
            }
            catch (Exception exception) when (!cancellationToken.IsCancellationRequested &&
                exception is HttpRequestException or JsonException or OperationCanceledException)
            {
                _logger.LogWarning("SmsHub history unavailable. Returning the legacy SMS report. Failure: {FailureType}, HTTP status: {StatusCode}",
                    exception.GetType().Name, (exception as HttpRequestException)?.StatusCode);
                return null;
            }
        }
    }
}
