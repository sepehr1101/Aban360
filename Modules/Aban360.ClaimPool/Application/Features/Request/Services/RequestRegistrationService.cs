using Aban360.ClaimPool.Application.Features.Base.Services;
using Aban360.ClaimPool.Application.Features.Request.Handler.Commands.Create.Contracts;
using Aban360.ClaimPool.Application.Features.Request.Handler.Commands.Create.Implementations;
using Aban360.ClaimPool.Application.Features.Request.Handler.Queries.Contracts;
using Aban360.ClaimPool.Domain.Constants;
using Aban360.ClaimPool.Domain.Features.Request.Dto.Commands;
using Aban360.ClaimPool.Domain.Features.Request.Dto.Queries;
using Aban360.ClaimPool.Persistence.Features.Land.Queries.Contracts;
using Aban360.ClaimPool.Persistence.Features.Request.Commands.Contracts;
using Aban360.ClaimPool.Persistence.Features.Request.Commands.Implementations;
using Aban360.ClaimPool.Persistence.Features.Request.Queries.Contracts;
using Aban360.Common.BaseEntities;
using Aban360.Common.Db.Dapper;
using Aban360.Common.Db.Services;
using Aban360.Common.Exceptions;
using Aban360.Common.Extensions;
using Aban360.Common.Literals;
using Aban360.Common.Timing;
using Aban360.ReportPool.Domain.Base;
using DNTPersianUtils.Core;
using FluentValidation;
using Microsoft.AspNetCore.Components.Forms;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using System.Data;
using Aban360.ClaimPool.Domain.Features.Land.Entities;
using Aban360.UserPool.Domain.Features.Auth.Dto.Commands;
using Aban360.UserPool.Domain.Features.Auth.Entities;
using Aban360.UserPool.Persistence.Features.Auth.Queries.Contracts;
using Dapper;
using System.Threading.Tasks;

namespace Aban360.ClaimPool.Application.Features.Request.Services;
public interface IRequestRegistrationService
{
    Task<(MoshtrakCreateDto, SetAssessmentTimeDataOutputDto?, Guid)> CreateNewBranchAsync(RequestNewBranchInputDto inputDto, int userName, CancellationToken cancellationToken);
    Task<(MoshtrakCreateDto, SetAssessmentTimeDataOutputDto?, Guid)> CreateAfterSaleAsync(RequestAfterSaleInputDto input, int userName, CancellationToken cancellationToken);
    Task<TrackingDuplicateValidationOutputDto> ValidateDuplicateAsync(TrackingDuplicateValidationInputDto inputDto, CancellationToken cancellationToken);
}

internal sealed partial class RequestRegistrationService : AbstractBaseConnection, IRequestRegistrationService, ILegacy1522RegistrationService
{
    private readonly IHttpContextAccessor _contextAccessor;
    private readonly ILogger<RequestRegistrationService> _logger;
    private readonly ICommonMemberQueryService _commonMemberQueryService;
    private readonly IMoshtrakQueryService _moshtrakQueryService;
    private readonly IExaminationScheduleQueryService _examinationScheduleQueryService;
    private readonly IExaminationQueryService _examinationQueryService;
    private readonly IOfficialHolidayQueryService _officialHolidayQueryService;
    private readonly IExaminerOffQueryService _examinerOffQueryService;
    private readonly IUserQueryService _userQueryService;
    private readonly IMoshtrakService _moshtrakService;
    private readonly IT51QueryService _zoneQueryService;
    private readonly IValidator<RequestNewBranchInputDto> _validator;
    static string _insertWayTitle = ReportLiterals.RayabPersian;
    static int _firstStepStatusId = (int)TrackingStatusEnum.RequestRegistered;
    static int _saleRequestTypeId = ReportLiterals.SaleRequestTypeId;
    static int _afterSaleRequesTypeId = ReportLiterals.AfterSaleRequestTypeId;
    static int _requestOrigin = 12;
    private readonly IValidator<RequestAfterSaleInputDto> _createAfterSaleValidator;
    static string _createAfterSaleInsertWayTitle = ReportLiterals.RayabPersian;
    static int _createAfterSaleFirstStepStatusId = (int)TrackingStatusEnum.RequestRegistered;
    static int _createAfterSaleRequestOrigin = 12;
    private readonly ITrackingQueryService _trackingQueryService;
    public RequestRegistrationService(IHttpContextAccessor contextAccessor, ICommonMemberQueryService commonMemberQueryService, IMoshtrakQueryService moshtrakQueryService, IExaminationScheduleQueryService examinationScheduleQueryService, IExaminationQueryService examinationQueryService, IMoshtrakService moshtrakService, IValidator<RequestNewBranchInputDto> validator, IConfiguration configuration, IValidator<RequestAfterSaleInputDto> createAfterSaleValidator, IT51QueryService zoneQueryService, ITrackingQueryService trackingQueryService, IOfficialHolidayQueryService officialHolidayQueryService, IExaminerOffQueryService examinerOffQueryService, IUserQueryService userQueryService, ILogger<RequestRegistrationService> logger) : base(configuration)
    {
        _contextAccessor = contextAccessor;
        _logger = logger;
        _contextAccessor.NotNull(nameof(contextAccessor));
        _commonMemberQueryService = commonMemberQueryService;
        _commonMemberQueryService.NotNull(nameof(commonMemberQueryService));
        _moshtrakQueryService = moshtrakQueryService;
        _moshtrakQueryService.NotNull(nameof(moshtrakQueryService));
        _examinationScheduleQueryService = examinationScheduleQueryService;
        _examinationScheduleQueryService.NotNull(nameof(examinationScheduleQueryService));
        _examinationQueryService = examinationQueryService;
        _examinationQueryService.NotNull(nameof(examinationQueryService));
        _officialHolidayQueryService = officialHolidayQueryService;
        _examinerOffQueryService = examinerOffQueryService;
        _userQueryService = userQueryService;
        _moshtrakService = moshtrakService;
        _moshtrakService.NotNull(nameof(moshtrakService));
        _validator = validator;
        _validator.NotNull(nameof(validator));
        _createAfterSaleValidator = createAfterSaleValidator;
        _createAfterSaleValidator.NotNull(nameof(createAfterSaleValidator));
        _trackingQueryService = trackingQueryService;
        _trackingQueryService.NotNull(nameof(trackingQueryService));
        _zoneQueryService = zoneQueryService;
        _zoneQueryService.NotNull(nameof(zoneQueryService));
    }

    public async Task<(MoshtrakCreateDto, SetAssessmentTimeDataOutputDto?, Guid)> CreateNewBranchAsync(RequestNewBranchInputDto inputDto, int userName, CancellationToken cancellationToken)
    {
        await CreateNewBranchValidate(inputDto, cancellationToken);
        MemberInfoGetDto? neighbourMemeberInfo = null;
        if (!string.IsNullOrWhiteSpace(inputDto.NeighbourBillId))
        {
            ZoneIdAndCustomerNumber neighbourCustomerInfo = await _commonMemberQueryService.Get(inputDto.NeighbourBillId);
            neighbourMemeberInfo = await _commonMemberQueryService.Get(neighbourCustomerInfo);
            if (!inputDto.IsSkipDuplicate)
            {
                await _moshtrakQueryService.CheckOpenRequest(inputDto.NationalCode, neighbourCustomerInfo.ZoneId);
            }
        }

        await SelectedServiceValidate(inputDto.SelectedServices, inputDto.ZoneId, _saleRequestTypeId);
        (MoshtrakCreateDto moshtrakCreateDto, TrackingInsertDto tracking) = await CreateNewBranchExecSql(inputDto, userName, neighbourMemeberInfo);
        SetAssessmentTimeDataOutputDto? assessmentTimeDto = await TryScheduleAssessmentAsync(moshtrakCreateDto, tracking,
            neighbourMemeberInfo?.ZoneId == inputDto.ZoneId ? neighbourMemeberInfo : null, cancellationToken);
        return (moshtrakCreateDto, assessmentTimeDto, tracking.TrackId);
    }

    private async Task CreateNewBranchValidate(RequestNewBranchInputDto inputDto, CancellationToken cancellationToken)
    {
        var validationResult = await _validator.ValidateAsync(inputDto, cancellationToken);
        if (!validationResult.IsValid)
        {
            var message = string.Join(", ", validationResult.Errors.Select(x => x.ErrorMessage));
            throw new CustomValidationException(message);
        }
    }

    private async Task<MoshtrakCreateDto> CreateNewBranchGetMoshtrackCreateDto(RequestNewBranchInputDto inputDto, int trackNumber, int zoneId)
    {
        MoshtrakServiceDto serviceSelected = _moshtrakService.GetServicesSelected(inputDto.SelectedServices);
        await CreateNewBranchSelectedServiceValidate(serviceSelected);
        return new MoshtrakCreateDto()
        {
            TrackNumber = trackNumber,
            ServiceGroupId = _saleRequestTypeId,
            StringTrackNumber = trackNumber.ToString().PadLeft(11, '0'),
            BillId = string.Empty,
            CustomerNumber = 0,
            NeighbourBillId = inputDto.NeighbourBillId,
            ZoneId = zoneId,
            NotificationMobile = inputDto.MobileNumber ?? string.Empty,
            UsageId = 0,
            MeterDiameterId = 0,
            BranchTypeId = 0,
            DiscountTypeId = 0,
            DiscountCount = 0,
            PhoneNumber = inputDto.PhoneNumber ?? string.Empty,
            MobileNumber = inputDto.MobileNumber,
            NationalCode = inputDto.NationalCode,
            FirstName = inputDto.FirstName,
            Surname = inputDto.Surname,
            FatherName = inputDto.FatherName ?? string.Empty,
            Premises = 0,
            ImprovementCommertial = 0,
            ImprovementDomestic = 0,
            ImprovementOverall = 0,
            Siphon100 = 0,
            Siphon125 = 0,
            Siphon150 = 0,
            Siphon200 = 0,
            MainSiphon = 0,
            CommonSiphon = 0,
            ContractualCapacity = 0,
            HouseValue = 0,
            CommertialUnit = 0,
            DomesticUnit = 0,
            OtherUnit = 0,
            IsNonPermanent = false,
            Address = inputDto.Address,
            PreViewId = string.Empty,
            CounterType = 0,
            InstallAgentState = 0,
            BlockId = string.Empty,
            InsertWayTitle = _insertWayTitle,
            PostalCode = string.Empty,
            ReadingNumber = string.Empty,
            IsSpecial = false,
            CertificateNumber = inputDto.BirthCertificateNumber ?? string.Empty,
            BrokerId = 0, //todo8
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

    private async Task CreateNewBranchSelectedServiceValidate(MoshtrakServiceDto serviceSelected)
    {
        ICollection<int> selectedItems = await _moshtrakService.GetServicesSelected(serviceSelected, _saleRequestTypeId);
        if (!selectedItems.Any())
        {
            throw new InvalidTrackingException(ExceptionLiterals.InvalidZeroServiceSelected);
        }
    }

    private TrackingInsertDto CreateNewBranchGetTrackingCreateDto(RequestNewBranchInputDto inputDto, int userName, int trackNumber, int zoneId)
    {
        return new TrackingInsertDto()
        {
            TrackNumber = trackNumber,
            ZoneId = zoneId,
            BillId = null,
            ServiceGroupId = _saleRequestTypeId,
            StatusId = _firstStepStatusId,
            InsertByUserId = userName,
            Description = inputDto.Description,
            NotificationMobile = inputDto.MobileNumber,
            NeighbourBillId = inputDto.NeighbourBillId,
            RequestOrigin = _requestOrigin,
        };
    }

    private async Task<(MoshtrakCreateDto, TrackingInsertDto)> CreateNewBranchExecSql(RequestNewBranchInputDto inputDto, int userName, MemberInfoGetDto? neighbour)
    {
        MoshtrakCreateDto moshtrakInsertDto;
        TrackingInsertDto trackingSetRequestInsertDto;
        string dbName = GetDbName(inputDto.ZoneId);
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
                T0CommandService t0CommandService = new(connection, transaction);
                await LockTrackingSequenceAsync(connection, transaction);
                if (!inputDto.IsSkipDuplicate && neighbour is not null)
                    await _moshtrakQueryService.CheckOpenRequest(inputDto.NationalCode, neighbour.ZoneId);
                int trackNumber = (int)(await t0CommandService.GetTrackNumber());
                moshtrakInsertDto = await CreateNewBranchGetMoshtrackCreateDto(inputDto, trackNumber, inputDto.ZoneId);
                trackingSetRequestInsertDto = CreateNewBranchGetTrackingCreateDto(inputDto, userName, trackNumber, inputDto.ZoneId);
                await moshtrakCommandService.Insert(moshtrakInsertDto, dbName);
                await trackingCommandService.Insert(trackingSetRequestInsertDto);
                transaction.Commit();
            }
        }

        return (moshtrakInsertDto, trackingSetRequestInsertDto);
    }

    // Serialize tracking number allocation and registration duplicate checks.
    private static Task<int> LockTrackingSequenceAsync(IDbConnection connection, IDbTransaction transaction) =>
        connection.QuerySingleAsync<int>("SELECT C1 FROM AbAndFazelab.dbo.T0 WITH (XLOCK, HOLDLOCK) WHERE C0 = 1", transaction: transaction);

    private async Task<SetAssessmentTimeDataOutputDto?> TryScheduleAssessmentAsync(MoshtrakCreateDto request,
        TrackingInsertDto tracking, MemberInfoGetDto? member, CancellationToken cancellationToken)
    {
        if (member is null || cancellationToken.IsCancellationRequested)
            return null;

        try
        {
            using IDbConnection connection = _sqlReportConnection;
            connection.Open();
            using IDbTransaction transaction = connection.BeginTransaction(IsolationLevel.Serializable);

            // Separate lock from T0: appointments must not hold up registration/number allocation.
            int lockResult = await connection.QuerySingleAsync<int>("""
                DECLARE @Result int;
                EXEC @Result = sys.sp_getapplock @Resource = N'Rayab:AutomaticAssessment',
                    @LockMode = 'Exclusive', @LockOwner = 'Transaction', @LockTimeout = 10000;
                SELECT @Result;
                """, transaction: transaction);
            if (lockResult < 0)
                throw new InvalidOperationException("Could not acquire automatic assessment lock.");

            // A manual assignment or a later workflow step may have been committed since registration.
            Guid? current = await connection.QueryFirstOrDefaultAsync<Guid?>("""
                SELECT TrackID FROM (
                    SELECT TOP (1) TrackID, Status, IsConsiderd
                    FROM AbAndFazelab.dbo.Tracking WITH (UPDLOCK, HOLDLOCK)
                    WHERE TrackNumber = @TrackNumber
                    ORDER BY DateAndTime DESC, TrackID DESC
                ) AS latest WHERE Status = 0 AND IsConsiderd = 0
                """, new { tracking.TrackNumber }, transaction);
            if (current != tracking.TrackId)
                return null;

            (int code, string date) = await FindAssessmentTimeAsync(connection, transaction, member);
            if (string.IsNullOrWhiteSpace(date))
                return null;

            bool isSale = tracking.ServiceGroupId == _saleRequestTypeId;
            bool isLegacy = tracking.RequestOrigin == Legacy1522Policy.Origin;
            TrackingInsertDuplicateDto next = new(tracking.TrackNumber, (int)TrackingStatusEnum.SetAssessmentTime,
                tracking.Description, tracking.InsertByUserId, tracking.RequestOrigin, true, false, isSale && !isLegacy ? 2 : 1);
            AssessmentInsertDto assessment = isSale
                ? await CreateNewBranchGetAssessmentInsertDto(next, code, date, tracking.ZoneId)
                : await CreateAfterSaleGetAssessmentInsertDto(next, tracking, member, code, date);
            // Prepare notification details before committing; no notification is advertised on rollback.
            Guid notificationTrackId = isLegacy ? next.TrackId : tracking.TrackId;
            SetAssessmentTimeDataOutputDto output = isSale
                ? await CreateNewBranchGetAssessmentTimeOutputDto(request, member, assessment, notificationTrackId)
                : await CreateAfterSaleGetAssessmentTimeOutputDto(request, assessment, notificationTrackId);
            TrackingCommandService trackingCommands = new(connection, transaction);
            await trackingCommands.UpdateIsConsiderdLatest(tracking.TrackNumber, true);
            await trackingCommands.InsertDuplicate(next);
            await new ExaminationCommandService(connection, transaction).Insert(assessment);
            transaction.Commit();
            return output;
        }
        catch (Exception exception)
        {
            // Registration and its operation log have already committed. Leave the request available for manual assignment.
            _logger.LogWarning(exception, "Automatic assessment failed for registered request {TrackNumber}.", tracking.TrackNumber);
            return null;
        }
    }

    private async Task<(int, string)> FindAssessmentTimeAsync(IDbConnection connection, IDbTransaction transaction, MemberInfoGetDto? member)
    {
        if (member is null || string.IsNullOrWhiteSpace(member.ReadingNumber))
            return (0, string.Empty);

        AssessmentScaduleGetDto[] schedules = (await _examinationScheduleQueryService.Get(member.ZoneId, member.ReadingNumber.Trim(),
            member.CustomerNumber > 95000000 || member.ZoneId > 140000))
            .Where(s => s.IsActive && s.AssessmentCode > 0).ToArray();
        if (schedules.Length == 0)
            return (0, string.Empty);

        ICollection<OfficialHoliday> holidays = await _officialHolidayQueryService.Get();
        HashSet<string> holidayDates = holidays.Select(h => h.DateJalali.Trim()).ToHashSet();
        HashSet<(int, string)> offDates = [];
        foreach (int code in schedules.Select(s => s.AssessmentCode).Distinct())
        {
            IEnumerable<AssessmentOffGetDto> daysOff = await _examinerOffQueryService.Get(code);
            foreach (AssessmentOffGetDto day in daysOff.Where(d => !d.IsCanceled))
                offDates.Add((code, day.OffDateJalali.Trim()));
        }

        return await AssessmentSchedulingPolicy.FindFirstAvailableAsync(DateTime.Today, schedules, holidayDates, offDates,
            (code, date) => connection.QuerySingleAsync<int>("""
                SELECT COUNT(*) FROM AbAndFazelab.dbo.Examination WITH (UPDLOCK, HOLDLOCK)
                WHERE ExaminerCode = @Code AND DayJalali = @Date
                """, new { Code = code, Date = date }, transaction));
    }

    private async Task<AssessmentGetDto> GetAssessmentContactAsync(int assessmentCode)
    {
        User? examiner = await _userQueryService.Get(assessmentCode.ToString());
        if (examiner is not null)
            return new AssessmentGetDto { Code = assessmentCode, FullName = examiner.FullName, PhoneNumber = examiner.Mobile };

        // Preserve the existing legacy lookup for examiners not yet present in Rayab's user directory.
        return await _examinationQueryService.Get(assessmentCode);
    }

    private async Task<AssessmentInsertDto> CreateNewBranchGetAssessmentInsertDto(TrackingInsertDuplicateDto trackingInsertSetTimeDto, int assessmentCode, string assessmentDateJalali, int zoneId)
    {
        AssessmentGetDto assessmentData = await GetAssessmentContactAsync(assessmentCode);
        string body = await new StreamReader(_contextAccessor.HttpContext.Request.Body).ReadToEndAsync();
        return new AssessmentInsertDto()
        {
            TrackNumber = trackingInsertSetTimeDto.TrackNumber,
            BillId = string.Empty,
            AssessmentCode = assessmentData.Code,
            AssessmentMobile = assessmentData.PhoneNumber,
            AssessmentName = assessmentData.FullName,
            ZoneId = zoneId,
            AssessmentDateJalali = assessmentDateJalali,
            AssessmentGregorianDateTime = ConvertDate.JalaliToDateTime(assessmentDateJalali, true),
            ResultId = null,
            Description = null,
            TrackId = trackingInsertSetTimeDto.TrackId,
            TrackIdResult = null,
            X1 = "0",
            Y1 = "0",
            X2 = "0",
            Y2 = "0",
            TrenchLenS = 0,
            TrenchLenW = 0,
            AsphaltLenW = 0,
            AsphaltLenS = 0,
            RockyLenS = 0,
            RockyLenW = 0,
            OtherLenS = 0,
            OtherLenW = 0,
            BasementDepth = 0,
            HasMap = false, //
            ReadingNumber = string.Empty,
            Premises = 0,
            HouseValue = 0,
            UsageId = 0,
            AllInJson = body
        };
    }

    private async Task<SetAssessmentTimeDataOutputDto> CreateNewBranchGetAssessmentTimeOutputDto(MoshtrakCreateDto moshtrakInsertDto, MemberInfoGetDto neighbourMemeberInfo, AssessmentInsertDto assessmentInsertDto, Guid trackId)
    {
        IEnumerable<NumericDictionary> moshtrakServiceSelected = await _moshtrakService.GetServicesSelectedDto(_moshtrakService.GetMoshtrakServiceDto(moshtrakInsertDto), moshtrakInsertDto.ServiceGroupId);
        string serviceSelected = string.Join(",", moshtrakServiceSelected.Select(m => m.Title));
        return new SetAssessmentTimeDataOutputDto()
        {
            TrackId = trackId,
            ServiceGroupId = moshtrakInsertDto.ServiceGroupId,
            TrackNumber = moshtrakInsertDto.TrackNumber,
            Address = moshtrakInsertDto.Address,
            FullName = $"{moshtrakInsertDto.FirstName} {moshtrakInsertDto.Surname}",
            MobileNumber = moshtrakInsertDto.NotificationMobile,
            BillId = moshtrakInsertDto.BillId,
            ServiceSelectedList = serviceSelected,
            NeighbourBillId = moshtrakInsertDto.NeighbourBillId,
            NeighbourAddress = neighbourMemeberInfo.Address,
            AssessmentName = assessmentInsertDto.AssessmentName,
            AssessmentCode = assessmentInsertDto.AssessmentCode,
            AssessmentMobileNumber = assessmentInsertDto.AssessmentMobile,
            AssessmentDateJalai = assessmentInsertDto.AssessmentDateJalali,
        };
    }

    public async Task<(MoshtrakCreateDto, SetAssessmentTimeDataOutputDto?, Guid)> CreateAfterSaleAsync(RequestAfterSaleInputDto input, int userName, CancellationToken cancellationToken)
    {
        await CreateAfterSaleInputValidate(input, cancellationToken);
        MemberInfoGetDto memberInfo = await CreateAfterSaleOpenRequestValidate(input);
        await SelectedServiceValidate(input.SelectedServices, memberInfo.ZoneId, _afterSaleRequesTypeId);
        (MoshtrakCreateDto moshtrakCreateDto, TrackingInsertDto tracking) = await CreateAfterSaleExecSql(input, memberInfo, userName);
        SetAssessmentTimeDataOutputDto? assessmentTimeDto = await TryScheduleAssessmentAsync(moshtrakCreateDto, tracking, memberInfo, cancellationToken);
        return (moshtrakCreateDto, assessmentTimeDto, tracking.TrackId);
    }

    private async Task CreateAfterSaleInputValidate(RequestAfterSaleInputDto inputDto, CancellationToken cancellationToken)
    {
        var validationResult = await _createAfterSaleValidator.ValidateAsync(inputDto, cancellationToken);
        if (!validationResult.IsValid)
        {
            var message = string.Join(", ", validationResult.Errors.Select(x => x.ErrorMessage));
            throw new CustomValidationException(message);
        }
    }

    private async Task<MemberInfoGetDto> CreateAfterSaleOpenRequestValidate(RequestAfterSaleInputDto input)
    {
        ZoneIdAndCustomerNumber zoneIdAndCustomerNumber = await _commonMemberQueryService.Get(input.BillId);
        MemberInfoGetDto memberInfo = await _commonMemberQueryService.Get(zoneIdAndCustomerNumber);
        await _moshtrakQueryService.CheckOpenRequest(memberInfo.CustomerNumber, memberInfo.ZoneId);
        return memberInfo;
    }

    private async Task<(MoshtrakCreateDto, TrackingInsertDto)> CreateAfterSaleExecSql(RequestAfterSaleInputDto input, MemberInfoGetDto memberInfo, int userName)
    {
        MoshtrakCreateDto moshtrakInsertDto;
        TrackingInsertDto trackingSetRequestInsertDto;
        string dbName = GetDbName(memberInfo.ZoneId);
        using (IDbConnection connection = _sqlReportConnection)
        {
            if (connection.State != ConnectionState.Open)
                connection.Open();
            using (IDbTransaction transaction = connection.BeginTransaction(IsolationLevel.Serializable))
            {
                MoshtrakCommandService moshtrakCommandService = new(connection, transaction);
                TrackingCommandService trackingCommandService = new(connection, transaction);
                T0CommandService t0CommandService = new(connection, transaction);
                await LockTrackingSequenceAsync(connection, transaction);
                await _moshtrakQueryService.CheckOpenRequest(memberInfo.CustomerNumber, memberInfo.ZoneId);
                int trackNumber = (int)(await t0CommandService.GetTrackNumber());
                moshtrakInsertDto = await CreateAfterSaleGetMoshtrackCreateDto(input, memberInfo, trackNumber);
                trackingSetRequestInsertDto = CreateAfterSaleGetTrackingCreateDto(input, memberInfo, userName, trackNumber);
                await moshtrakCommandService.Insert(moshtrakInsertDto, dbName);
                await trackingCommandService.Insert(trackingSetRequestInsertDto);
                transaction.Commit();
            }
        }

        return (moshtrakInsertDto, trackingSetRequestInsertDto);
    }

    private async Task<MoshtrakCreateDto> CreateAfterSaleGetMoshtrackCreateDto(RequestAfterSaleInputDto inputDto, MemberInfoGetDto memberInfo, int trackNumber) //todo
    {
        MoshtrakServiceDto serviceSelected = _moshtrakService.GetServicesSelected(inputDto.SelectedServices);
        await CreateAfterSaleSelectedServiceValidate(serviceSelected);
        return new MoshtrakCreateDto()
        {
            TrackNumber = trackNumber,
            ServiceGroupId = _afterSaleRequesTypeId,
            StringTrackNumber = trackNumber.ToString().PadLeft(11, '0'),
            BillId = memberInfo.BillId,
            CustomerNumber = memberInfo.CustomerNumber,
            NeighbourBillId = null,
            ZoneId = memberInfo.ZoneId,
            NotificationMobile = inputDto.NotificationNumber ?? string.Empty,
            UsageId = memberInfo.UsageId,
            MeterDiameterId = memberInfo.MeterDiameterId,
            BranchTypeId = memberInfo.UseStateId,
            DiscountTypeId = memberInfo.DiscountId,
            DiscountCount = memberInfo.DiscountCount,
            PhoneNumber = memberInfo.PhoneNumber,
            MobileNumber = memberInfo.MobileNumber,
            NationalCode = memberInfo.NationalCode,
            FirstName = memberInfo.FirstName,
            Surname = memberInfo.Surname,
            FatherName = memberInfo.FatherName,
            Premises = memberInfo.Premises,
            ImprovementCommertial = memberInfo.CommercialImprovement,
            ImprovementDomestic = memberInfo.DomesticImprovement,
            ImprovementOverall = memberInfo.OverallImprovement,
            Siphon100 = memberInfo.Siphon100,
            Siphon125 = memberInfo.Siphon125,
            Siphon150 = memberInfo.Siphon150,
            Siphon200 = memberInfo.Siphon200,
            MainSiphon = int.Parse(memberInfo.MainSiphon),
            CommonSiphon = memberInfo.CommonSiphon1,
            ContractualCapacity = memberInfo.ContractualCapacity,
            HouseValue = 0, //todo
            CommertialUnit = memberInfo.CommercialUnit,
            DomesticUnit = memberInfo.DomesticUnit,
            OtherUnit = memberInfo.OtherUnit,
            IsNonPermanent = false,
            Address = inputDto.Address,
            PreViewId = string.Empty, //todo
            CounterType = memberInfo.DeletionStateId,
            InstallAgentState = 0, //todo
            BlockId = string.IsNullOrWhiteSpace(memberInfo.BlockCode) ? string.Empty : memberInfo.BlockCode,
            InsertWayTitle = _createAfterSaleInsertWayTitle,
            PostalCode = inputDto.PostalCode??memberInfo.PostalCode,
            IsSpecial = memberInfo.IsSpecial,
            ReadingNumber = memberInfo.ReadingNumber,
            CertificateNumber = string.Empty,
            BrokerId = 0, //todo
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

    private async Task CreateAfterSaleSelectedServiceValidate(MoshtrakServiceDto serviceSelected)
    {
        ICollection<int> selectedItems = await _moshtrakService.GetServicesSelected(serviceSelected, _afterSaleRequesTypeId);
        if (!selectedItems.Any())
        {
            throw new InvalidTrackingException(ExceptionLiterals.InvalidZeroServiceSelected);
        }
    }

    private TrackingInsertDto CreateAfterSaleGetTrackingCreateDto(RequestAfterSaleInputDto inputDto, MemberInfoGetDto memberInfo, int userName, int trackNumber)
    {
        return new TrackingInsertDto()
        {
            TrackNumber = trackNumber,
            ZoneId = memberInfo.ZoneId,
            BillId = memberInfo.BillId,
            ServiceGroupId = _afterSaleRequesTypeId,
            StatusId = _createAfterSaleFirstStepStatusId,
            InsertByUserId = userName,
            Description = inputDto.Description,
            NotificationMobile = inputDto.MobileNumber,
            NeighbourBillId = null,
            RequestOrigin = _createAfterSaleRequestOrigin
        };
    }

    private async Task<AssessmentInsertDto> CreateAfterSaleGetAssessmentInsertDto(TrackingInsertDuplicateDto trackingInsertSetTimeDto, TrackingInsertDto previousTrackingInfo, MemberInfoGetDto memberInfo, int assessmentCode, string assessmentDateJalali)
    {
        AssessmentGetDto assessmentData = await GetAssessmentContactAsync(assessmentCode);
        string body = await new StreamReader(_contextAccessor.HttpContext.Request.Body).ReadToEndAsync();
        return new AssessmentInsertDto()
        {
            TrackNumber = trackingInsertSetTimeDto.TrackNumber,
            BillId = previousTrackingInfo.BillId ?? string.Empty,
            AssessmentCode = assessmentData.Code,
            AssessmentMobile = assessmentData.PhoneNumber,
            AssessmentName = assessmentData.FullName,
            ZoneId = previousTrackingInfo.ZoneId,
            AssessmentDateJalali = assessmentDateJalali,
            AssessmentGregorianDateTime = ConvertDate.JalaliToDateTime(assessmentDateJalali, true).Value,
            ResultId = null,
            Description = null,
            TrackId = trackingInsertSetTimeDto.TrackId,
            TrackIdResult = null,
            X1 = "0",
            Y1 = "0",
            X2 = "0",
            Y2 = "0",
            TrenchLenS = 0,
            TrenchLenW = 0,
            AsphaltLenW = 0,
            AsphaltLenS = 0,
            RockyLenS = 0,
            RockyLenW = 0,
            OtherLenS = 0,
            OtherLenW = 0,
            BasementDepth = 0,
            HasMap = false, //
            ReadingNumber = memberInfo.ReadingNumber ?? string.Empty,
            Premises = 0,
            HouseValue = 0,
            UsageId = memberInfo.UsageId,
            AllInJson = body
        };
    }

    private async Task<SetAssessmentTimeDataOutputDto> CreateAfterSaleGetAssessmentTimeOutputDto(MoshtrakCreateDto moshtrakInsertDto, AssessmentInsertDto assessmentInsertDto, Guid trackId)
    {
        IEnumerable<NumericDictionary> moshtrakServiceSelected = await _moshtrakService.GetServicesSelectedDto(_moshtrakService.GetMoshtrakServiceDto(moshtrakInsertDto), moshtrakInsertDto.ServiceGroupId);
        string serviceSelected = string.Join(",", moshtrakServiceSelected.Select(m => m.Title));
        return new SetAssessmentTimeDataOutputDto()
        {
            TrackId = trackId,
            ServiceGroupId = moshtrakInsertDto.ServiceGroupId,
            TrackNumber = moshtrakInsertDto.TrackNumber,
            Address = moshtrakInsertDto.Address,
            FullName = $"{moshtrakInsertDto.FirstName} {moshtrakInsertDto.Surname}",
            MobileNumber = moshtrakInsertDto.NotificationMobile,
            BillId = moshtrakInsertDto.BillId,
            ServiceSelectedList = serviceSelected,
            NeighbourBillId = moshtrakInsertDto.NeighbourBillId,
            NeighbourAddress = string.Empty,
            AssessmentName = assessmentInsertDto.AssessmentName,
            AssessmentCode = assessmentInsertDto.AssessmentCode,
            AssessmentMobileNumber = assessmentInsertDto.AssessmentMobile,
            AssessmentDateJalai = assessmentInsertDto.AssessmentDateJalali,
        };
    }

    public async Task<TrackingDuplicateValidationOutputDto> ValidateDuplicateAsync(TrackingDuplicateValidationInputDto inputDto, CancellationToken cancellationToken)
    {
        var (moshtrakSearch, moshtrakSearchType, regionAndZoneInfo) = await ValidateDuplicateGetMoshtrakDto(inputDto);
        MoshtrakOutputDto? moshtrakInfo = moshtrakSearch is not null ? (await _moshtrakQueryService.GetValid(moshtrakSearch, moshtrakSearchType, false)).OrderBy(m => m.IsRegistered).ThenByDescending(m => m.RequestDateJalali).FirstOrDefault() : null;
        TrackingOutputDto? latestTrackingInfo = await _trackingQueryService.GetLatest(moshtrakInfo?.TrackNumber ?? 0, false);
        TrackingOutputDto? firstTrackingInfo = await _trackingQueryService.GetFirstStep(moshtrakInfo?.TrackNumber ?? 0, false);
        NumericDictionary? requestOrigin = RequestOrigin.GetRequestOrigin(firstTrackingInfo?.RequestOriginId ?? 0);
        IEnumerable<NumericDictionary> serviceSelected = new List<NumericDictionary>();
        if (moshtrakInfo is not null)
        {
            MoshtrakServiceDto moshtrakServiceDto = ValidateDuplicateGetMoshtrakService(moshtrakInfo);
            serviceSelected = latestTrackingInfo is null ? new List<NumericDictionary>() : await _moshtrakService.GetServicesSelectedDto(moshtrakServiceDto, latestTrackingInfo.ServiceGroupId);
        }

        return ValidateDuplicateGetResultDto(inputDto, serviceSelected, moshtrakInfo, latestTrackingInfo, firstTrackingInfo, requestOrigin, regionAndZoneInfo);
    }

    private async Task<(MoshtrakGetDto?, MoshtrakSearchTypeEnum, RegionAndZoneGetDto?)> ValidateDuplicateGetMoshtrakDto(TrackingDuplicateValidationInputDto inputDto)
    {
        RegionAndZoneGetDto? regionAndZoneInfo = null;
        MoshtrakGetDto? moshtrakSearch = null;
        MoshtrakSearchTypeEnum moshtrakSearchType = 0;
        if (inputDto.ValidationType == TrackingDuplicateValidationTypeEnum.ByNationalCode)
        {
            if (!string.IsNullOrWhiteSpace(inputDto.NeighbourBillId))
            {
                ZoneIdAndCustomerNumber neighbourZoneInfo = await _commonMemberQueryService.Get(inputDto.NeighbourBillId);
                MemberInfoGetDto neighbourInfo = await _commonMemberQueryService.Get(neighbourZoneInfo);
                regionAndZoneInfo = new(neighbourInfo.RegionId, neighbourInfo.RegionTitle, neighbourInfo.ZoneId, neighbourInfo.ZoneTitle);
                moshtrakSearch = new(neighbourZoneInfo.ZoneId, null, inputDto.NationalCode, null);
            }

            moshtrakSearchType = MoshtrakSearchTypeEnum.ByNationalCode;
        }

        if (inputDto.ValidationType == TrackingDuplicateValidationTypeEnum.ByBillId)
        {
            ZoneIdAndCustomerNumber customerZoneInfo = await _commonMemberQueryService.Get(inputDto.BillId);
            MemberInfoGetDto customerInfo = await _commonMemberQueryService.Get(customerZoneInfo);
            regionAndZoneInfo = new(customerInfo.RegionId, customerInfo.RegionTitle, customerInfo.ZoneId, customerInfo.ZoneTitle);
            moshtrakSearch = new(customerZoneInfo.ZoneId, customerZoneInfo.CustomerNumber, null, null);
            moshtrakSearchType = MoshtrakSearchTypeEnum.ByCustomerNumber;
        }

        return (moshtrakSearch, moshtrakSearchType, regionAndZoneInfo);
    }

    private MoshtrakServiceDto ValidateDuplicateGetMoshtrakService(MoshtrakOutputDto serviceSelected)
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

    private TrackingDuplicateValidationOutputDto ValidateDuplicateGetResultDto(TrackingDuplicateValidationInputDto inputDto, IEnumerable<NumericDictionary>? serviceSelected, MoshtrakOutputDto? moshtrakInfo, TrackingOutputDto? latestTrackingInfo, TrackingOutputDto? firstTrackingInfo, NumericDictionary? requestOrigin, RegionAndZoneGetDto? regionAndZoneInfo)
    {
        return new TrackingDuplicateValidationOutputDto()
        {
            Id = moshtrakInfo?.Id ?? 0,
            ZoneId = regionAndZoneInfo?.ZoneId ?? 0,
            ZoneTitle = regionAndZoneInfo?.ZoneTitle ?? string.Empty,
            RegionId = regionAndZoneInfo?.RegionId ?? 0,
            RegionTitle = regionAndZoneInfo?.RegionTitle ?? string.Empty,
            BillId = latestTrackingInfo?.BillId ?? inputDto.BillId ?? string.Empty,
            CustomerNumber = moshtrakInfo?.CustomerNumber ?? 0,
            NationalCode = moshtrakInfo?.NationalCode ?? inputDto.NationalCode ?? string.Empty,
            TrackNumber = moshtrakInfo?.TrackNumber ?? 0,
            FirstName = moshtrakInfo?.FirstName ?? string.Empty,
            Surname = moshtrakInfo?.Surname ?? string.Empty,
            FatherName = moshtrakInfo?.FatherName ?? string.Empty,
            PhoneNumber = moshtrakInfo?.PhoneNumber ?? string.Empty,
            MobileNumber = moshtrakInfo?.MobileNumber ?? string.Empty,
            NotificationNumber = latestTrackingInfo?.NotificationMobile ?? string.Empty,
            Address = moshtrakInfo?.Address ?? string.Empty,
            CertificateNumber = moshtrakInfo?.CertificateNumber ?? string.Empty,
            Description = moshtrakInfo?.Description ?? string.Empty,
            NeighbourBillId = moshtrakInfo?.NeighbourBillId ?? inputDto.NeighbourBillId ?? string.Empty,
            PostalCode = moshtrakInfo?.PostalCode ?? string.Empty,
            RequestDateJalali = moshtrakInfo?.RequestDateJalali ?? string.Empty,
            IsDuplicate = (moshtrakInfo?.IsRegistered ?? true) ? false : true,
            LatestStatusId = latestTrackingInfo?.StatusId ?? 0,
            LatestStatusTitle = latestTrackingInfo?.StatusTitle ?? string.Empty,
            RequestOriginId = firstTrackingInfo?.RequestOriginId ?? 0,
            RequestOrigin = requestOrigin?.Title ?? string.Empty,
            ServiceSelected = serviceSelected
        };
    }

    private async Task SelectedServiceValidate(ICollection<int> selectedServices, int zoneId, int requestTypeId)
    {
        MoshtrakServiceDto serviceSelected = _moshtrakService.GetServicesSelected(selectedServices);
        SewageStateEnum sewageState = await _zoneQueryService.GetSewageState(zoneId, true);

        if (requestTypeId == _saleRequestTypeId)
        {
            if (sewageState == SewageStateEnum.Must && !serviceSelected.HasEnsheabFazelab)
            {
                throw new AfterSaleException(ExceptionLiterals.MustSelectSewageOffering);
            }
        }
        if (sewageState == SewageStateEnum.None && serviceSelected.HasEnsheabFazelab)
        {
            throw new AfterSaleException(ExceptionLiterals.NoSelectSewageOffering);
        }
    }
}
