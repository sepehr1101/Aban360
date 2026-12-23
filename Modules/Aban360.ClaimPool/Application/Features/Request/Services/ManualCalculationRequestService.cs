using Aban360.CalculationPool.Domain.Features.Sale.Dto.Output;
using Aban360.ClaimPool.Domain.Constants;
using Aban360.ClaimPool.Domain.Features.Request.Dto.Commands;
using Aban360.ClaimPool.Domain.Features.Request.Dto.Queries;
using Aban360.ClaimPool.Persistence.Features.Land.Queries.Contracts;
using Aban360.ClaimPool.Persistence.Features.Request.Commands.Implementations;
using Aban360.ClaimPool.Persistence.Features.Request.Queries.Contracts;
using Aban360.ClaimPool.Persistence.Features.Request.Queries.Implementations;
using Aban360.Common.ApplicationUser;
using Aban360.Common.BaseEntities;
using Aban360.Common.Db.Constants.Literals;
using Aban360.Common.Db.Dapper;
using Aban360.Common.Db.Services;
using Aban360.Common.Exceptions;
using Aban360.Common.Extensions;
using Aban360.ReportPool.Domain.Base;
using DNTPersianUtils.Core;
using FluentValidation;
using FluentValidation.Results;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Configuration;
using System.Data;

namespace Aban360.ClaimPool.Application.Features.Request.Services;
public interface IManualCalculationRequestService
{
    Task<SaleAndAfterSaleDataOutputDto> InsertAsync(KartInsertManualInputDto inputDto, IAppUser appUser, CancellationToken cancellationToken);
    Task RemoveAsync(KartRemoveManualInputDto inputDto, CancellationToken cancellationToken);
}

internal sealed class ManualCalculationRequestService : AbstractBaseConnection, IManualCalculationRequestService
{
    private readonly IHttpContextAccessor _contextAccessor;
    private readonly ITrackingQueryService _trackingQueryService;
    private readonly IMoshtrakQueryService _moshtrakQueryService;
    private readonly IT100QueryService _t100QueryService;
    private readonly IT15QueryService _discountTypeQueryService;
    private readonly IValidator<KartInsertManualInputDto> _insertValidator;
    private readonly IValidator<KartRemoveManualInputDto> _removeValidator;
    private static readonly string ManualInsertedBy = ReportLiterals.RayabPersian;
    private const int ManualSerial = 10000;
    private const int ManualOperator = 666;
    private const int ManualKartTypeId = 8;

    public ManualCalculationRequestService(IHttpContextAccessor contextAccessor, ITrackingQueryService trackingQueryService, IMoshtrakQueryService moshtrakQueryService, IT100QueryService t100QueryService, IT15QueryService discountTypeQueryService, IValidator<KartInsertManualInputDto> validator, IConfiguration configuration, IValidator<KartRemoveManualInputDto> removeValidator) : base(configuration)
    {
        _contextAccessor = contextAccessor;
        _contextAccessor.NotNull(nameof(contextAccessor));
        _trackingQueryService = trackingQueryService;
        _trackingQueryService.NotNull(nameof(trackingQueryService));
        _moshtrakQueryService = moshtrakQueryService;
        _moshtrakQueryService.NotNull(nameof(moshtrakQueryService));
        _t100QueryService = t100QueryService;
        _t100QueryService.NotNull(nameof(t100QueryService));
        _discountTypeQueryService = discountTypeQueryService;
        _discountTypeQueryService.NotNull(nameof(discountTypeQueryService));
        _insertValidator = validator;
        _insertValidator.NotNull(nameof(validator));
        _removeValidator = removeValidator;
        _removeValidator.NotNull(nameof(removeValidator));
    }

    public async Task<SaleAndAfterSaleDataOutputDto> InsertAsync(KartInsertManualInputDto inputDto, IAppUser appUser, CancellationToken cancellationToken)
    {
        await ValidateAsync(_insertValidator, inputDto, cancellationToken);
        TrackingOutputDto trackingInfo = await _trackingQueryService.GetLatest(inputDto.TrackNumber);
        ValidateManualStatus(trackingInfo.StatusId);
        MoshtrakOutputDto moshtrakInfo = (await _moshtrakQueryService.Get(new MoshtrakGetDto(trackingInfo.ZoneId, null, null, inputDto.TrackNumber), MoshtrakSearchTypeEnum.ByTrackNumber)).FirstOrDefault();
        KartInsertDto kartRow = CreateManualKartRow(inputDto, moshtrakInfo);
        GhestUpdateDto installmentUpdate = new(trackingInfo.StringTrackNumber, kartRow.FinalAmount);
        NumericDictionary amountItemInfo = await _t100QueryService.Get(inputDto.AmountItemId, true);
        NumericDictionary discountTypeInfo = await _discountTypeQueryService.Get(kartRow.DiscountTypeId, false);
        string opLogText = string.Format(OpLogLiterals.RequestOfferingInsertOpLog, amountItemInfo.Title, inputDto.TrackNumber, kartRow.FinalAmount, inputDto.CategoryType.ToString());
        string dbName = GetDbName(trackingInfo.ZoneId);
        await PersistInsertionAsync(kartRow, installmentUpdate, trackingInfo, dbName, opLogText, appUser);

        return new SaleAndAfterSaleDataOutputDto(
            (short)kartRow.AmountItemId,
            amountItemInfo.Title,
            kartRow.FinalAmount + kartRow.DiscountAmount,
            kartRow.DiscountAmount,
            kartRow.FinalAmount,
            kartRow.DiscountTypeId,
            discountTypeInfo.Title,
            true);
    }

    public async Task RemoveAsync(KartRemoveManualInputDto inputDto, CancellationToken cancellationToken)
    {
        await ValidateAsync(_removeValidator, inputDto, cancellationToken);
        TrackingOutputDto trackingInfo = await _trackingQueryService.GetLatest(inputDto.TrackNumber);
        ValidateManualStatus(trackingInfo.StatusId);
        string dbName = GetDbName(trackingInfo.ZoneId);
        await PersistRemovalAsync(inputDto.Id, trackingInfo, dbName);
    }

    private static void ValidateManualStatus(int statusId)
    {
        if ((TrackingStatusEnum)statusId is not (TrackingStatusEnum.SetAssessmentResult or TrackingStatusEnum.ReCalculation or TrackingStatusEnum.CalculationConfirmed))
            throw new InvalidTrackingException(Aban360.Common.Literals.ExceptionLiterals.InvalidStatusId);
    }

    private async Task PersistInsertionAsync(KartInsertDto kartRow, GhestUpdateDto installmentUpdate, TrackingOutputDto trackingInfo, string dbName, string opLogText, IAppUser appUser)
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
                await trackingCommandService.EnsureLatestAsync(trackingInfo);
                KartCommandService kartCommandService = new(connection, transaction);
                GhestCommandService ghestCommandService = new(connection, transaction);
                OpLogWithTransactionCommandService opLogCommandService = new(_contextAccessor, connection, transaction);
                await kartCommandService.Insert(kartRow, false, dbName);
                await ghestCommandService.UpdateManualAmountAsync(installmentUpdate, trackingInfo.ZoneId, dbName);
                await opLogCommandService.Insert(opLogText, appUser);
                transaction.Commit();
            }
        }
    }

    private async Task ValidateAsync<T>(IValidator<T> validator, T inputDto, CancellationToken cancellationToken)
    {
        ValidationResult validationResult = await validator.ValidateAsync(inputDto, cancellationToken);
        if (!validationResult.IsValid)
        {
            string message = string.Join(", ", validationResult.Errors.Select(error => error.ErrorMessage));
            throw new CustomValidationException(message);
        }
    }

    private KartInsertDto CreateManualKartRow(KartInsertManualInputDto inputDto, MoshtrakOutputDto moshtrakInfo)
    {
        // Manual items have no discount; keep the entered amount and its sign for every category.
        long amount = inputDto.Amount;
        return new KartInsertDto()
        {
            ZoneId = moshtrakInfo.ZoneId,
            CustomerNumber = moshtrakInfo.CustomerNumber,
            ReadingNumber = moshtrakInfo.ReadingNumber,
            StringTrackNumber = moshtrakInfo.TrackNumber.ToString().PadLeft(11, '0'),
            Serial = ManualSerial,
            Barge = 0,
            CurrentDateJalali = DateTime.Now.ToShortPersianDateString(),
            DueDateJalali = DateTime.Now.AddMonths(1).ToShortPersianDateString(),
            DiscountTypeId = 0,
            FinalAmount = amount,
            Amount = amount,
            DiscountAmount = 0,
            PardN = amount,
            PardG = 0,
            Sum = amount,
            AmountItemId = inputDto.AmountItemId, //From T100
            SiphonId = moshtrakInfo.MainSiphon,
            UsageId = moshtrakInfo.UsageId,
            IsRegister = false,
            TotalServicesAmount = amount,
            FirstInstallment = amount,
            JGEST_FA = 0,
            PishFa = 0,
            InstallmentPercent = 100,
            Operator = ManualOperator,
            DomesticUnit = moshtrakInfo.DomesticUnit,
            CommercialUnit = moshtrakInfo.CommercialUnit,
            OtherUnit = moshtrakInfo.OtherUnit,
            KartTypeId = ManualKartTypeId,
            InsertedBy = ManualInsertedBy,
            BankDateJalali = string.Empty,
            Installment = 0,
            InstallmentCount = 1,
            MeterDiameterId = moshtrakInfo.MeterDiameterId,
            Ser = 0,
            Type = (int)inputDto.CategoryType,
        };
    }

    private async Task PersistRemovalAsync(int kartId, TrackingOutputDto trackingInfo, string dbName)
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
                await trackingCommandService.EnsureLatestAsync(trackingInfo);
                KartCommandService kartCommandService = new(connection, transaction);
                GhestCommandService ghestCommandService = new(connection, transaction);
                long removedAmount = await kartCommandService.RemoveManualItemAsync(kartId, ManualSerial,
                    trackingInfo.ZoneId, trackingInfo.StringTrackNumber, dbName);
                GhestUpdateDto installmentUpdate = new(trackingInfo.StringTrackNumber, checked(-removedAmount));
                await ghestCommandService.UpdateManualAmountAsync(installmentUpdate, trackingInfo.ZoneId, dbName);
                transaction.Commit();
            }
        }
    }
}
