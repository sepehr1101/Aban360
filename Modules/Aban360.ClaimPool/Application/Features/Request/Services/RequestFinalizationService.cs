using Aban360.ClaimPool.Domain.Constants;
using Aban360.ClaimPool.Domain.Features.Land.Dto.Commands;
using Aban360.ClaimPool.Domain.Features.Request.Dto.Commands;
using Aban360.ClaimPool.Domain.Features.Request.Dto.Queries;
using Aban360.ClaimPool.Persistence.Features.Land.Commands.Implementations;
using Aban360.ClaimPool.Persistence.Features.Request.Commands.Implementations;
using Aban360.ClaimPool.Persistence.Features.Request.Queries.Contracts;
using Aban360.Common.ApplicationUser;
using Aban360.Common.BaseEntities;
using Aban360.Common.Db.Constants.Literals;
using Aban360.Common.Db.Dapper;
using Aban360.Common.Db.Services;
using Aban360.Common.Exceptions;
using Aban360.Common.Extensions;
using Aban360.Common.Enums;
using Aban360.Common.Literals;
using Aban360.InstallationPool.Domain.Features.Definition.Entities;
using Aban360.InstallationPool.Persistence.Features.Queries.Contracts;
using Aban360.NotificationPool.Application.Features.Sms;
using Aban360.OldCalcPool.Persistence.Features.Processing.Queries.Contracts;
using Aban360.ReportPool.Domain.Base;
using DNTPersianUtils.Core;
using FluentValidation;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using System.Data;

namespace Aban360.ClaimPool.Application.Features.Request.Services;

public interface IRequestFinalizationService
{
    Task RequestCofirmeAsync(RequestConfirmInputDto inputDto, IAppUser appUser, CancellationToken cancellationToken);
    Task AmountRequestConfirmAsync(SetCalculationRequestInputDto inputDto, int userCode, CancellationToken cancellationToken);
    Task SetBillIdAsync(int trackNumber, CancellationToken cancellationToken);
}

internal sealed class RequestFinalizationService : AbstractBaseConnection, IRequestFinalizationService
{
    public RequestFinalizationService(IHttpContextAccessor contextAccessor, ITrackingQueryService trackingQueryService, IMoshtrakQueryService moshtrakQueryService, IExaminationQueryService examinationQueryService, ICommonMemberQueryService commonMemberQueryService, ICommonZoneService commonZoneService, IValidator<RequestConfirmInputDto> validator, IConfiguration configuration, IGhestQueryService ghestQueryService, IVariabService variabService, IT52QueryService t52QueryService,
        IEquipmentBrokerZoneQueryService equipmentBrokerZoneQueryService, ISmsOldHandler smsOldHandler,
        ILogger<RequestFinalizationService> logger) : base(configuration)
    {
        _contextAccessor = contextAccessor;
        _contextAccessor.NotNull(nameof(contextAccessor));
        _trackingQueryService = trackingQueryService;
        _trackingQueryService.NotNull(nameof(trackingQueryService));
        _moshtrakQueryService = moshtrakQueryService;
        _moshtrakQueryService.NotNull(nameof(moshtrakQueryService));
        _examinationQueryService = examinationQueryService;
        _examinationQueryService.NotNull(nameof(examinationQueryService));
        _commonMemberQueryService = commonMemberQueryService;
        _commonMemberQueryService.NotNull(nameof(commonMemberQueryService));
        _commonZoneService = commonZoneService;
        _commonZoneService.NotNull(nameof(commonZoneService));
        _validator = validator;
        _validator.NotNull(nameof(validator));
        _ghestQueryService = ghestQueryService;
        _ghestQueryService.NotNull(nameof(ghestQueryService));
        _memberQueryService = commonMemberQueryService;
        _memberQueryService.NotNull(nameof(commonMemberQueryService));
        _variabService = variabService;
        _variabService.NotNull(nameof(variabService));
        _t52QueryService = t52QueryService;
        _t52QueryService.NotNull(nameof(t52QueryService));
        _equipmentBrokerZoneQueryService = equipmentBrokerZoneQueryService;
        _equipmentBrokerZoneQueryService.NotNull(nameof(equipmentBrokerZoneQueryService));
        _smsOldHandler = smsOldHandler;
        _smsOldHandler.NotNull(nameof(smsOldHandler));
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));
    }

    private readonly IEquipmentBrokerZoneQueryService _equipmentBrokerZoneQueryService;
    private readonly ISmsOldHandler _smsOldHandler;
    private readonly ILogger<RequestFinalizationService> _logger;
    private readonly IHttpContextAccessor _contextAccessor;
    private readonly ITrackingQueryService _trackingQueryService;
    private readonly IMoshtrakQueryService _moshtrakQueryService;
    private readonly IExaminationQueryService _examinationQueryService;
    private readonly ICommonMemberQueryService _commonMemberQueryService;
    private readonly ICommonZoneService _commonZoneService;
    private readonly IValidator<RequestConfirmInputDto> _validator;
    private string _currentDateJalali = DateTime.Now.ToShortPersianDateString();
    private int _amountConfirmedStatusId = (int)TrackingStatusEnum.AmountIsConfirmed;
    private int _requestConfirmStatusId = (int)TrackingStatusEnum.Registered;
    private int _validCounterStateCode = (int)CounterStateCodeEnum.Common;
    private int _saleGroupServiceId = ReportLiterals.SaleRequestTypeId;
    private int _operator = ReportLiterals.RayabOperator;
    static int _requestOrigin = 12;
    public async Task RequestCofirmeAsync(RequestConfirmInputDto inputDto, IAppUser appUser, CancellationToken cancellationToken)
    {
        await RequestCofirmeInputValidate(inputDto, cancellationToken);
        TrackingOutputDto trackingInfo = await _trackingQueryService.GetLatest(inputDto.TrackNumber);
        AssessmentDataOutputDto assessmentInfo = await _examinationQueryService.GetLatestByTrackNumber(inputDto.TrackNumber);
        MoshtrakOutputDto? moshtrakInfo = (await _moshtrakQueryService.Get(new MoshtrakGetDto(trackingInfo.ZoneId, null, null, inputDto.TrackNumber), MoshtrakSearchTypeEnum.ByTrackNumber)).FirstOrDefault();
        RequestCofirmeValidate(moshtrakInfo, trackingInfo);
        bool isSale = trackingInfo.ServiceGroupId == _saleGroupServiceId;
        MoshtrakSabtUpdateDto moshtrakUpdateDto = new(moshtrakInfo.Id, true, inputDto.Description);
        TrackingInsertDuplicateDto trackingInsertDto = new(inputDto.TrackNumber, _requestConfirmStatusId, inputDto.Description, int.Parse(appUser.Username), _requestOrigin, true, false);
        CustomerInsertDto? customerInsertDto = new();
        CustomerUpdateDto? customerUpdateDto = new();
        if (isSale)
        {
            customerInsertDto = RequestCofirmeGetCustomerInsertDto(moshtrakInfo, trackingInfo, assessmentInfo);
        }
        else
        {
            MemberInfoGetDto memberInfo = await _commonMemberQueryService.Get(new ZoneIdAndCustomerNumber(trackingInfo.ZoneId, moshtrakInfo.CustomerNumber));
            customerUpdateDto = RequestCofirmeGetCustomerUpdateAfterSetNewValues(moshtrakInfo, memberInfo);
        }

        await RequestCofirmeExecSql(moshtrakUpdateDto, trackingInsertDto, customerInsertDto, customerUpdateDto, appUser, trackingInfo, moshtrakInfo, isSale);

        if (isSale && moshtrakInfo.HasBroker)
        {
            await TrySendEquipmentPurchaseSmsAsync(trackingInfo, moshtrakInfo);
        }
    }

    private async Task RequestCofirmeExecSql(MoshtrakSabtUpdateDto moshtrakUpdateDto, TrackingInsertDuplicateDto trackingInsertDto, CustomerInsertDto? customerInsertDto, CustomerUpdateDto? customerUpdateDto, IAppUser appUser, TrackingOutputDto trackingInfo, MoshtrakOutputDto moshtrakInfo, bool isSale)
    {
        int trackNumber = trackingInsertDto.TrackNumber;
        int zoneId = moshtrakInfo.ZoneId;
        string dbName = GetDbName(zoneId);
        int archMemRecordId = 0;
        using (IDbConnection connection = _sqlReportConnection)
        {
            if (connection.State != ConnectionState.Open)
            {
                connection.Open();
            }

            using (IDbTransaction transaction = connection.BeginTransaction(IsolationLevel.Serializable))
            {
                MoshtrakCommandService moshtrakCommandService = new(connection, transaction);
                TrackingCommandService trackingCommandService = new(connection, transaction);
                MembersCommandService membersCommandService = new(connection, transaction);
                ArchMemCommandService archMemCommandService = new(connection, transaction);
                ClientsCommandService clientsCommandService = new(connection, transaction);
                OpLogWithTransactionCommandService opLogCommandService = new(_contextAccessor, connection, transaction);
                await moshtrakCommandService.UpdateSabt(moshtrakUpdateDto, dbName);
                await trackingCommandService.UpdateIsConsiderdLatest(trackNumber, true);
                await trackingCommandService.InsertDuplicate(trackingInsertDto);
                if (isSale)
                {
                    await membersCommandService.Insert(customerInsertDto, dbName);
                    archMemRecordId = await archMemCommandService.InsertNew(customerInsertDto, dbName);
                }
                else
                {
                    await membersCommandService.Update(customerUpdateDto, dbName);
                    archMemRecordId = await archMemCommandService.Insert(customerUpdateDto, dbName, dbName);
                }

                string opLogText = string.Format(OpLogLiterals.RequestConfirmTracking, trackNumber, zoneId, archMemRecordId);
                await clientsCommandService.InsertByArchMemId(archMemRecordId, dbName);
                KartCommandService kartCommandService = new(connection, transaction);
                await kartCommandService.FinalizeRequestAsync(dbName, trackingInfo, moshtrakInfo);
                await opLogCommandService.Insert(opLogText, appUser);
                transaction.Commit();
            }
        }
    }

    private CustomerInsertDto RequestCofirmeGetCustomerInsertDto(MoshtrakOutputDto moshtrakInfo, TrackingOutputDto trackingInfo, AssessmentDataOutputDto assessmentInfo)
    {
        return new CustomerInsertDto()
        {
            ZoneId = moshtrakInfo.ZoneId,
            CustomerNumber = moshtrakInfo.CustomerNumber,
            BillId = trackingInfo.BillId,
            X = assessmentInfo.X1 ?? string.Empty,
            Y = assessmentInfo.Y1 ?? string.Empty,
            ReadingNumber = moshtrakInfo.ReadingNumber, //todo
            FirstName = moshtrakInfo.FirstName ?? string.Empty,
            Surname = moshtrakInfo.Surname ?? string.Empty,
            Address = moshtrakInfo.Address ?? string.Empty,
            PostalCode = moshtrakInfo.PostalCode ?? string.Empty,
            Plaque = string.Empty, //
            NationalCode = moshtrakInfo.NationalCode,
            PhoneNumber = moshtrakInfo.PhoneNumber ?? string.Empty,
            MobileNumber = moshtrakInfo.MobileNumber,
            FatherName = moshtrakInfo.FatherName,
            BranchTypeId = moshtrakInfo.BranchTypeId,
            UsageSellId = moshtrakInfo.UsageId,
            UsageConsumptionId = moshtrakInfo.UsageId,
            EmptyUnit = 0, //
            CommertialUnit = moshtrakInfo.CommercialUnit,
            DomesticUnit = moshtrakInfo.DomesticUnit,
            OtherUnit = moshtrakInfo.OtherUnit,
            ImprovementCommertial = moshtrakInfo.ImprovementCommercial,
            ImprovementDomestic = moshtrakInfo.ImprovementDomestic,
            ImprovementOverall = moshtrakInfo.ImprovementOverall,
            Premises = moshtrakInfo.Premises,
            HouseholdNumber = 0, //
            HouseholdDateJalali = string.Empty, //
            MeterDiamterId = moshtrakInfo.MeterDiameterId,
            IsSpecial = moshtrakInfo.IsSpecial,
            ContractualCapacity = moshtrakInfo.ContractualCapacity,
            WaterDebt = 0,
            C20 = 0,
            NAb = 0,
            NFaz = 0,
            MeterInstallationDateJalali = string.Empty,
            MeterRequestDateJalali = _currentDateJalali,
            SewageInstallationDateJalali = string.Empty,
            SewageRequestDateJalali = moshtrakInfo.HasEnsheabFazelab ? _currentDateJalali : string.Empty,
            Siphon100 = moshtrakInfo.Siphon100,
            Siphon125 = moshtrakInfo.Siphon125,
            Siphon150 = moshtrakInfo.Siphon150,
            Siphon200 = moshtrakInfo.Siphon200,
            Siphon5 = 0, //
            Siphon6 = 0, //
            Siphon7 = 0, //
            Siphon8 = 0, //
            MainSiphon = moshtrakInfo.MainSiphon,
            CommonSiphon = moshtrakInfo.CommonSiphon,
            Operator = _operator,
            DeletionStateId = _validCounterStateCode,
            BodySerial = string.Empty,
            MeterRegisterDateJalali = string.Empty,
            SewageRegisterDateJalali = string.Empty,
            GuildId = 0,
        };
    }

    private CustomerUpdateDto RequestCofirmeGetCustomerUpdateDto(MemberInfoGetDto memberInfo)
    {
        return new CustomerUpdateDto()
        {
            Id = memberInfo.Id,
            ZoneId = memberInfo.ZoneId,
            CustomerNumber = memberInfo.CustomerNumber,
            BillId = memberInfo.BillId,
            X = memberInfo.X ?? string.Empty,
            Y = memberInfo.Y ?? string.Empty,
            ReadingNumber = memberInfo.ReadingNumber,
            FirstName = memberInfo.FirstName ?? string.Empty,
            Surname = memberInfo.Surname ?? string.Empty,
            Address = memberInfo.Address ?? string.Empty,
            PostalCode = memberInfo.PostalCode ?? string.Empty,
            Plaque = memberInfo.Plaque,
            NationalCode = memberInfo.NationalCode,
            PhoneNumber = memberInfo.PhoneNumber ?? string.Empty,
            MobileNumber = memberInfo.MobileNumber,
            FatherName = memberInfo.FatherName,
            BranchTypeId = memberInfo.UseStateId,
            UsageSellId = memberInfo.UsageId,
            UsageConsumptionId = memberInfo.UsageId,
            EmptyUnit = memberInfo.EmptyUnit,
            CommertialUnit = memberInfo.CommercialUnit,
            DomesticUnit = memberInfo.DomesticUnit,
            OtherUnit = memberInfo.OtherUnit,
            ImprovementCommertial = memberInfo.CommercialImprovement,
            ImprovementDomestic = memberInfo.DomesticImprovement,
            ImprovementOverall = memberInfo.OverallImprovement,
            Premises = memberInfo.Premises,
            HouseholdNumber = memberInfo.HouseholdNumber,
            HouseholdDateJalali = memberInfo.HouseholdDateJalali,
            MeterDiameterId = memberInfo.MeterDiameterId,
            IsSpecial = memberInfo.IsSpecial,
            ContractualCapacity = memberInfo.ContractualCapacity,
            MeterInstallationDateJalali = memberInfo.MeterInstallationDateJalali,
            MeterRequestDateJalali = memberInfo.MeterRequestDateJalali,
            SewageInstallationDateJalali = memberInfo.SiphonInstallationDateJalali,
            SewageRequestDateJalali = memberInfo.SiphonRequestDateJalali,
            Siphon100 = memberInfo.Siphon100,
            Siphon125 = memberInfo.Siphon125,
            Siphon150 = memberInfo.Siphon150,
            Siphon200 = memberInfo.Siphon200,
            Siphon5 = memberInfo.Siphon5,
            Siphon6 = memberInfo.Siphon6,
            Siphon7 = memberInfo.Siphon7,
            Siphon8 = memberInfo.Siphon8,
            MainSiphon = int.Parse(memberInfo.MainSiphon),
            CommonSiphon = memberInfo.CommonSiphon1,
            Operator = _operator,
            DeletionStateId = memberInfo.DeletionStateId,
            BodySerial = memberInfo.BodySerial,
            MeterRegisterDateJalali = memberInfo.MeterInstalltionRegisterDateJalali,
            SewageRegisterDateJalali = memberInfo.SiphonInstalltionRegisterDateJalali,
            GuildId = 0,
        };
    }

    private CustomerUpdateDto RequestCofirmeGetCustomerUpdateAfterSetNewValues(MoshtrakOutputDto moshtrakInfo, MemberInfoGetDto memberInfo)
    {
        CustomerUpdateDto updateDto = RequestCofirmeGetCustomerUpdateDto(memberInfo);
        MoshtrakServiceDto moshtrackService = RequestCofirmeGetMoshtrakService(moshtrakInfo);
        if (moshtrackService.HasEnsheabFazelab)
        {
            updateDto.SewageRequestDateJalali = _currentDateJalali;
            updateDto.Siphon100 = moshtrakInfo.Siphon100;
            updateDto.Siphon125 = moshtrakInfo.Siphon125;
            updateDto.Siphon150 = moshtrakInfo.Siphon150;
            updateDto.Siphon200 = moshtrakInfo.Siphon200;
            updateDto.Siphon5 = 0;
            updateDto.Siphon6 = 0;
            updateDto.Siphon7 = 0;
            updateDto.Siphon8 = 0;
            updateDto.MainSiphon = moshtrakInfo.MainSiphon;
            updateDto.CommonSiphon = moshtrakInfo.CommonSiphon;
        }

        if (moshtrackService.HasTaqirName)
        {
            updateDto.FirstName = moshtrakInfo.FirstName ?? string.Empty;
            updateDto.Surname = moshtrakInfo.Surname ?? string.Empty;
            updateDto.FatherName = moshtrakInfo.FatherName ?? string.Empty;
            updateDto.MobileNumber = moshtrakInfo.MobileNumber;
            updateDto.PhoneNumber = moshtrakInfo.PhoneNumber ?? string.Empty;
            updateDto.NationalCode = moshtrakInfo.NationalCode ?? string.Empty;
            updateDto.Address = moshtrakInfo.Address;
            updateDto.PostalCode = moshtrakInfo.PostalCode ?? string.Empty;
        }

        if (moshtrackService.HasTaqirVahed)
        {
            updateDto.CommertialUnit = moshtrakInfo.CommercialUnit;
            updateDto.DomesticUnit = moshtrakInfo.DomesticUnit;
            updateDto.OtherUnit = moshtrakInfo.OtherUnit;
            updateDto.ImprovementCommertial = moshtrakInfo.ImprovementCommercial;
            updateDto.ImprovementDomestic = moshtrakInfo.ImprovementDomestic;
            updateDto.ImprovementOverall = moshtrakInfo.ImprovementOverall;
        }

        if (moshtrackService.HasTaqirKarbari)
        {
            updateDto.UsageSellId = moshtrakInfo.UsageId;
        }

        if (moshtrackService.HasTaqirQotrEnsheab)
        {
            updateDto.MeterDiameterId = moshtrakInfo.MeterDiameterId;
        }

        if (moshtrackService.HasSifoonEzafe)
        {
            updateDto.Siphon100 = moshtrakInfo.Siphon100;
            updateDto.Siphon125 = moshtrakInfo.Siphon125;
            updateDto.Siphon150 = moshtrakInfo.Siphon150;
            updateDto.Siphon200 = moshtrakInfo.Siphon200;
            updateDto.Siphon5 = 0;
            updateDto.Siphon6 = 0;
            updateDto.Siphon7 = 0;
            updateDto.Siphon8 = 0;
        }

        if (moshtrackService.HasTaqirQotrSifoon)
        {
            updateDto.MainSiphon = moshtrakInfo.MainSiphon;
        }

        if (moshtrackService.HasZarfiatQarardadi)
        {
            updateDto.ContractualCapacity = moshtrakInfo.ContractualCapacity;
        }

        return updateDto;
    }

    private async Task RequestCofirmeInputValidate(RequestConfirmInputDto inputDto, CancellationToken cancellationToken)
    {
        var validationResult = await _validator.ValidateAsync(inputDto, cancellationToken);
        if (!validationResult.IsValid)
        {
            var message = string.Join(", ", validationResult.Errors.Select(x => x.ErrorMessage));
            throw new CustomValidationException(message);
        }
    }

    private void RequestCofirmeValidate(MoshtrakOutputDto? moshtrakInfo, TrackingOutputDto trackingInfo)
    {
        if (moshtrakInfo is null)
        {
            throw new InvalidTrackingException(ExceptionLiterals.InvalidTrackNumber);
        }

        if (moshtrakInfo.IsRegistered)
        {
            throw new InvalidTrackingException(ExceptionLiterals.NotFoundAnyOpenTrack);
        }

        if (trackingInfo.StatusId != _amountConfirmedStatusId)
        {
            throw new InvalidTrackingException("پرونده در وضعیت «تأیید مبلغ شده» نیست. جزئیات را در بخش پیگیری درخواست مشاهده نمایید.");
        }

        if (moshtrakInfo.CustomerNumber <= 0 || string.IsNullOrWhiteSpace(trackingInfo.BillId))
        {
            throw new InvalidTrackingException(ExceptionLiterals.SetBillId);
        }
    }

    private MoshtrakServiceDto RequestCofirmeGetMoshtrakService(MoshtrakOutputDto serviceSelected)
    {
        return new MoshtrakServiceDto()
        {
            s0 = serviceSelected.s0,
            s1 = serviceSelected.s1,
            s2 = serviceSelected.s2,
            s3 = serviceSelected.s3,
            s4 = serviceSelected.s4,
            s5 = serviceSelected.s5,
            s8 = serviceSelected.s8,
            s9 = serviceSelected.s9,
            s10 = serviceSelected.s10,
            s11 = serviceSelected.s11,
            s12 = serviceSelected.s12,
            s13 = serviceSelected.s13,
            s14 = serviceSelected.s14,
            s15 = serviceSelected.s15,
            s16 = serviceSelected.s16,
            s17 = serviceSelected.s17,
            s18 = serviceSelected.s18,
            s19 = serviceSelected.s19,
            s20 = serviceSelected.s20,
            s21 = serviceSelected.s21,
            s22 = serviceSelected.s22,
            s23 = serviceSelected.s23,
            s24 = serviceSelected.s24,
            s25 = serviceSelected.s25,
            s26 = serviceSelected.s26,
            s27 = serviceSelected.s27,
            s28 = serviceSelected.s28,
            s29 = serviceSelected.s29,
            s30 = serviceSelected.s30,
            s31 = serviceSelected.s31,
            s32 = serviceSelected.s32,
            s33 = serviceSelected.s33,
            s34 = serviceSelected.s34,
            s35 = serviceSelected.s35,
            s36 = serviceSelected.s36,
            s37 = serviceSelected.s37,
            s38 = serviceSelected.s38,
            s39 = serviceSelected.s39,
            s40 = serviceSelected.s40,
            s41 = serviceSelected.s41,
            s42 = serviceSelected.s42,
            s43 = serviceSelected.s43,
            s44 = serviceSelected.s44,
            s45 = serviceSelected.s45,
            s46 = serviceSelected.s46,
            s47 = serviceSelected.s47,
            s48 = serviceSelected.s48,
        };
    }

    private readonly IGhestQueryService _ghestQueryService;
    static int _amountIsConfirmedStatus = (int)TrackingStatusEnum.AmountIsConfirmed;
    static int _calculationConfirmedStatus = (int)TrackingStatusEnum.CalculationConfirmed;
    public async Task AmountRequestConfirmAsync(SetCalculationRequestInputDto inputDto, int userCode, CancellationToken cancellationToken)
    {
        TrackingOutputDto latestTrackingInfo = await _trackingQueryService.GetLatest(inputDto.TrackNumber);
        IEnumerable<InstallmentRequestDataOutputDto> installments = await _ghestQueryService.Get(latestTrackingInfo.StringTrackNumber, latestTrackingInfo.ZoneId);
        AmountRequestConfirmValidate(installments, latestTrackingInfo.StatusId);
        TrackingInsertDuplicateDto trackingInsertDuplicateDto = new(latestTrackingInfo.TrackNumber, _amountIsConfirmedStatus, inputDto.Description, userCode, _requestOrigin, true, false);
        await AmountRequestConfirmExecuteSqlCommand(trackingInsertDuplicateDto);
    }

    private void AmountRequestConfirmValidate(IEnumerable<InstallmentRequestDataOutputDto> installments, int previousStatusId)
    {
        if (!installments.Any())
        {
            throw new InvalidTrackingException(ExceptionLiterals.InvalidEmpyInstallment);
        }

        if (previousStatusId != _calculationConfirmedStatus)
        {
            throw new InvalidTrackingException(ExceptionLiterals.InvalidStatusId);
        }
    }

    private async Task AmountRequestConfirmExecuteSqlCommand(TrackingInsertDuplicateDto trackingInsertDuplicateDto)
    {
        using (IDbConnection connection = _sqlReportConnection)
        {
            if (connection.State != ConnectionState.Open)
            {
                connection.Open();
            }

            using (IDbTransaction transaction = connection.BeginTransaction(IsolationLevel.ReadUncommitted))
            {
                TrackingCommandService trackingCommandService = new(connection, transaction);
                await trackingCommandService.UpdateIsConsiderdLatest(trackingInsertDuplicateDto.TrackNumber, true);
                await trackingCommandService.InsertDuplicate(trackingInsertDuplicateDto);
                transaction.Commit();
            }
        }
    }

    private readonly ICommonMemberQueryService _memberQueryService;
    private readonly IVariabService _variabService;
    private readonly IT52QueryService _t52QueryService;
    static int _setAssessmentResult = (int)TrackingStatusEnum.SetAssessmentResult;
    static int _reCalculateRequired = (int)TrackingStatusEnum.ReCalculation;
    static int[] _allowedStatus =
    {
        _reCalculateRequired,
        _setAssessmentResult
    };
    public async Task SetBillIdAsync(int trackNumber, CancellationToken cancellationToken)
    {
        if (trackNumber <= 0)
            throw new InvalidTrackNumberException(ExceptionLiterals.InvalidTrackNumber);
        IAppUser appUser = new AppUser(_contextAccessor.HttpContext?.User
            ?? throw new InvalidTrackingException("اطلاعات کاربر در دسترس نیست."));

        using Microsoft.Data.SqlClient.SqlConnection connection = _sqlReportConnection;
        await connection.OpenAsync(cancellationToken);
        using IDbTransaction transaction = connection.BeginTransaction(IsolationLevel.Serializable);
        BillIdAssignmentStore store = new(connection, transaction);
        await store.AcquireAssignmentLock(cancellationToken);
        TrackingOutputDto latestTrackingInfo = await store.GetTracking(trackNumber, cancellationToken);
        if (latestTrackingInfo.ServiceGroupId != _saleGroupServiceId)
            throw new InvalidTrackingException("اختصاص ردیف فقط برای فروش انشعاب جدید مجاز است.");
        if (!_allowedStatus.Contains(latestTrackingInfo.StatusId))
        {
            throw new InvalidTrackingException(ExceptionLiterals.InvalidStatusId);
        }

        if (!string.IsNullOrWhiteSpace(latestTrackingInfo.BillId))
        {
            throw new InvalidTrackingException(ExceptionLiterals.CantSetBillIdDuplicate);
        }

        int zoneId = latestTrackingInfo.ZoneId;
        if (zoneId <= 0 || zoneId == 140000)
            throw new InvalidTrackingException("ناحیه پرونده برای تخصیص ردیف معتبر نیست.");
        await _commonZoneService.IsUserInZone(appUser, zoneId);
        string dbName = GetDbName(zoneId);
        BillIdAssignmentStore.AssignmentRequest request = await store.GetRequest(dbName, zoneId, trackNumber, cancellationToken);
        if (request.RegistrationState != 0)
            throw new InvalidTrackingException(ExceptionLiterals.TrackingRegistered);
        if ((request.CustomerNumber ?? 0) != 0)
            throw new InvalidTrackingException("این پرونده دارای ردیف است یا ردیف نامعتبر دارد.");
        if (string.IsNullOrWhiteSpace(request.StringTrackNumber))
            throw new InvalidTrackingException(ExceptionLiterals.InvalidTrackNumber);

        int rawCustomerNumber = await _variabService.GetAndRenewRadif(zoneId, connection, transaction, cancellationToken);
        int customerNumber = SetBillIdGetCustomerNumber(rawCustomerNumber, zoneId);
        string _3digitZoneId = await _t52QueryService.GetForAssignment(new ZoneIdAndCustomerNumber(zoneId, customerNumber), connection, transaction, cancellationToken);
        string billId = TransactionIdGenerator.GenerateBillId(customerNumber.ToString(), _3digitZoneId);
        if (!TransactionIdGenerator.IsBillIdStructureValid(billId))
            throw new InvalidTrackingException("ساختار شناسه قبض تولیدشده نامعتبر است.");
        await store.EnsureAvailable(dbName, zoneId, customerNumber, billId, trackNumber, cancellationToken);
        await store.Assign(dbName, latestTrackingInfo, request, customerNumber, billId, cancellationToken);
        OpLogWithTransactionCommandService opLog = new(_contextAccessor, connection, transaction);
        await opLog.Insert(string.Format(OpLogLiterals.SetBillIdAssignment, trackNumber, zoneId, customerNumber, billId), appUser);
        transaction.Commit();
    }

    private static int SetBillIdGetCustomerNumber(int rawCustomerNumber, int zoneId)
    {
        if (rawCustomerNumber <= 0)
            throw new InvalidTrackingException("ردیف آماده تخصیص نامعتبر است.");
        string raw = rawCustomerNumber.ToString(System.Globalization.CultureInfo.InvariantCulture);
        string formatted = zoneId is >= 131301 and <= 131305
            ? $"{zoneId % 10}{TransactionIdGenerator.AppendCheckDigit(raw)}"
            : zoneId >= 140000 ? TransactionIdGenerator.AppendCheckDigit(raw) : raw;
        if (!int.TryParse(formatted, out int customerNumber) || customerNumber is <= 0 or > 99999999
            || (zoneId >= 140000 && customerNumber < 95000000))
            throw new InvalidTrackingException("ردیف تولیدشده خارج از محدوده معتبر است.");
        return customerNumber;
    }

    private async Task TrySendEquipmentPurchaseSmsAsync(TrackingOutputDto trackingInfo, MoshtrakOutputDto moshtrakInfo)
    {
        string? mobile = moshtrakInfo.NotificationMobile;
        if (string.IsNullOrWhiteSpace(mobile))
        {
            _logger.LogWarning("Equipment SMS skipped for confirmed request {TrackNumber}: missing notification mobile.",
                trackingInfo.TrackNumber);
            return;
        }

        try
        {
            string link = await BuildEquipmentPurchaseLinkAsync(trackingInfo, moshtrakInfo);
            string sms = string.Format(SmsTemplates.RequestBrokerReffer, moshtrakInfo.ZoneTitle,
                moshtrakInfo.FullName, trackingInfo.BillId, link, Environment.NewLine);
            await _smsOldHandler.Send(mobile, sms, trackingInfo.TrackId);
        }
        catch (Exception exception)
        {
            // The request is already committed. A notification failure must not prompt a second confirmation.
            _logger.LogError(exception, "Equipment SMS failed for confirmed request {TrackNumber}.", trackingInfo.TrackNumber);
        }
    }

    private async Task<string> BuildEquipmentPurchaseLinkAsync(TrackingOutputDto trackingInfo, MoshtrakOutputDto moshtrakInfo)
    {
        EquipmentBrokerZone? brokerZone = await _equipmentBrokerZoneQueryService.GetByZoneId(trackingInfo.ZoneId);
        string? link = brokerZone?.EquipmentBroker?.ApiUrl;
        if (string.IsNullOrWhiteSpace(link))
        {
            throw new InvalidTrackingException(ExceptionLiterals.NotFoundEquipmentBrokerZoneInfo);
        }

        if (link.Contains("your-packId", StringComparison.Ordinal))
        {
            string packId = GetPackId(moshtrakInfo.MeterDiameterId, moshtrakInfo.CounterType);
            link = link.Replace("your-packId", packId);
        }

        return link.Replace("your-trackNumber", trackingInfo.TrackNumber.ToString())
                   .Replace("your-kit-code", moshtrakInfo.KitId.ToString());
    }

    private static string GetPackId(int meterDiameterId, int counterType)
    {
        const int ordinary = 1;
        const int smart = 2;
        if (counterType == 0)
        {
            counterType = ordinary;
        }

        return (counterType, meterDiameterId) switch
        {
            (ordinary, 1) => "kit-1",
            (ordinary, 2) => "kit-2",
            (ordinary, 3) => "kit-3",
            (ordinary, 4 or 5) => "kit-4",
            (ordinary, 6) => "kit-5",
            (smart, 1) => "kit-6",
            (smart, 2) => "kit-7",
            (smart, 3) => "kit-8",
            (smart, 4 or 5) => "kit-9",
            _ => throw new InvalidTrackingException(ExceptionLiterals.NotFoundPackId)
        };
    }
}
