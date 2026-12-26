using Aban360.CalculationPool.Domain.Features.Sale.Dto.Output;
using Aban360.ClaimPool.Domain.Constants;
using Aban360.ClaimPool.Domain.Features.Request.Dto.Commands;
using Aban360.ClaimPool.Domain.Features.Request.Dto.Queries;
using Aban360.ClaimPool.Persistence.Features.Request.Commands.Implementations;
using Aban360.ClaimPool.Persistence.Features.Request.Queries.Contracts;
using Aban360.Common.BaseEntities;
using Aban360.Common.Db.Dapper;
using Aban360.Common.Exceptions;
using Aban360.Common.Extensions;
using Aban360.Common.Literals;
using Microsoft.Extensions.Configuration;
using System.Data;

namespace Aban360.ClaimPool.Application.Features.Request.Services;
public interface ICalculationRequestWorkflowService
{
    Task<SetCalculationRequestOutputDto> CalculationRequestConfirmAsync(SetCalculationRequestInputDto inputDto, int userCode, CancellationToken cancellationToken);
    Task ReCalculationRequestAsync(TrackNumberWithDescriptionInputDto inputDto, int userCode, CancellationToken cancellationToken);
    Task<ReportOutput<SaleAndAfterSaleHeaderOutputDto, SaleAndAfterSaleDataOutputDto>> CalculationRequestDisplayAsync(int trackNumber, CancellationToken cancellationToken);
}

internal sealed class CalculationRequestWorkflowService : AbstractBaseConnection, ICalculationRequestWorkflowService
{
    public CalculationRequestWorkflowService(ITrackingQueryService trackingQueryService, IMoshtrakQueryService moshtrakQueryService, IGhestQueryService ghestQueryService, IConfiguration configuration, IKartQueryService kartQueryService) : base(configuration)
    {
        _trackingQueryService = trackingQueryService;
        _trackingQueryService.NotNull(nameof(trackingQueryService));
        _moshtrakQueryService = moshtrakQueryService;
        _moshtrakQueryService.NotNull(nameof(moshtrakQueryService));
        _ghestQueryService = ghestQueryService;
        _ghestQueryService.NotNull(nameof(ghestQueryService));
        _kartQueryService = kartQueryService;
        _kartQueryService.NotNull(nameof(kartQueryService));
    }

    private readonly ITrackingQueryService _trackingQueryService;
    private readonly IMoshtrakQueryService _moshtrakQueryService;
    private readonly IGhestQueryService _ghestQueryService;
    private readonly IKartQueryService _kartQueryService;
    private const int RequestOrigin = 12;

    public async Task<SetCalculationRequestOutputDto> CalculationRequestConfirmAsync(SetCalculationRequestInputDto inputDto, int userCode, CancellationToken cancellationToken)
    {
        TrackingOutputDto latestTrackingInfo = await _trackingQueryService.GetLatest(inputDto.TrackNumber);
        MoshtrakOutputDto moshtrakInfo = (await _moshtrakQueryService.GetValid(new MoshtrakGetDto(latestTrackingInfo.ZoneId, null, null, latestTrackingInfo.TrackNumber), MoshtrakSearchTypeEnum.ByTrackNumber)).FirstOrDefault();
        IEnumerable<InstallmentRequestDataOutputDto> installments = await _ghestQueryService.Get(latestTrackingInfo.StringTrackNumber, latestTrackingInfo.ZoneId);
        ValidateConfirmation(installments, latestTrackingInfo, moshtrakInfo.CustomerNumber);
        TrackingInsertDuplicateDto trackingStep = new(latestTrackingInfo.TrackNumber, (int)TrackingStatusEnum.CalculationConfirmed, inputDto.Description, userCode, RequestOrigin, true, false);
        await RecordCalculationStatusAsync(trackingStep, latestTrackingInfo);
        return new SetCalculationRequestOutputDto(inputDto.TrackNumber, inputDto.Description, latestTrackingInfo.ServiceGroupId, latestTrackingInfo.ServiceGroupTitle);
    }

    private async Task RecordCalculationStatusAsync(TrackingInsertDuplicateDto trackingStep, TrackingOutputDto trackingInfo)
    {
        using (IDbConnection connection = _sqlReportConnection)
        {
            if (connection.State != ConnectionState.Open)
            {
                connection.Open();
            }

            using (IDbTransaction transaction = connection.BeginTransaction(IsolationLevel.Serializable))
            {
                TrackingCommandService trackingCommandService = new(connection, transaction);
                await trackingCommandService.MarkLatestForFinalizationAsync(trackingInfo);
                await trackingCommandService.InsertDuplicate(trackingStep);
                transaction.Commit();
            }
        }
    }

    private void ValidateConfirmation(IEnumerable<InstallmentRequestDataOutputDto> installments, TrackingOutputDto latestTrackingInfo, int customerNumber)
    {
        if (!installments.Any())
        {
            throw new InvalidTrackingException(ExceptionLiterals.InvalidCalculationConfirmed);
        }

        if (customerNumber == 0 || string.IsNullOrWhiteSpace(latestTrackingInfo.BillId))
        {
            throw new InvalidTrackingException(ExceptionLiterals.SetBillId);
        }

        TrackingStatusEnum status = (TrackingStatusEnum)latestTrackingInfo.StatusId;
        if (status is not (TrackingStatusEnum.ReCalculation or TrackingStatusEnum.SetAssessmentResult or TrackingStatusEnum.CalculationConfirmed))
        {
            throw new InvalidTrackingException(ExceptionLiterals.InvalidStatusId);
        }
    }

    public async Task ReCalculationRequestAsync(TrackNumberWithDescriptionInputDto inputDto, int userCode, CancellationToken cancellationToken)
    {
        TrackingOutputDto trackingInfo = await _trackingQueryService.GetLatest(inputDto.TrackNumber);
        MoshtrakOutputDto moshtrakInfo = (await _moshtrakQueryService.Get(new MoshtrakGetDto(trackingInfo.ZoneId, null, null, inputDto.TrackNumber), MoshtrakSearchTypeEnum.ByTrackNumber)).FirstOrDefault();
        ValidateRecalculation(trackingInfo.StatusId, moshtrakInfo.IsRegistered);
        TrackingInsertDuplicateDto trackingStep = new(inputDto.TrackNumber, (int)TrackingStatusEnum.ReCalculation, inputDto.Description, userCode, RequestOrigin, true, false);
        await RecordCalculationStatusAsync(trackingStep, trackingInfo);
    }

    private void ValidateRecalculation(int statusId, bool isRegistered)
    {
        TrackingStatusEnum status = (TrackingStatusEnum)statusId;
        if (isRegistered || status is TrackingStatusEnum.ReCalculation or TrackingStatusEnum.Deleted)
        {
            throw new InvalidTrackingException(ExceptionLiterals.InvalidStatusId);
        }
    }

    static string _title = "مبالغ و تخفیفات";
    public async Task<ReportOutput<SaleAndAfterSaleHeaderOutputDto, SaleAndAfterSaleDataOutputDto>> CalculationRequestDisplayAsync(int trackNumber, CancellationToken cancellationToken)
    {
        TrackingOutputDto trackingInfo = await _trackingQueryService.GetLatest(trackNumber);
        IEnumerable<CalculationRequestDisplayDataOutputDto> kartRows = await _kartQueryService.Get(trackingInfo.StringTrackNumber, trackingInfo.ZoneId);
        List<SaleAndAfterSaleDataOutputDto> resultData = kartRows.Select(row => new SaleAndAfterSaleDataOutputDto(
            row.Id, row.Title, row.Amount, row.Discount, row.FinalAmount,
            row.DiscountTypeId, row.DiscountTypeTitle, row.Removable)).ToList();
        long amount = resultData.Sum(row => row.Amount);
        long discount = resultData.Sum(row => row.Discount) ?? 0;
        SaleAndAfterSaleHeaderOutputDto header = new(amount, discount, resultData.Sum(row => row.FinalAmount), resultData.Count, trackingInfo.TrackId);
        return new ReportOutput<SaleAndAfterSaleHeaderOutputDto, SaleAndAfterSaleDataOutputDto>(_title, header, resultData);
    }
}
