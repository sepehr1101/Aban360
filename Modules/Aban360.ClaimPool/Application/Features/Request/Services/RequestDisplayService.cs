using Aban360.ClaimPool.Persistence.Features.Request;
using Aban360.ClaimPool.Application.Features.Request.Handler.Commands.Create.Implementations;
using Aban360.ClaimPool.Domain.Constants;
using Aban360.ClaimPool.Domain.Features.Request.Dto.Commands;
using Aban360.ClaimPool.Domain.Features.Request.Dto.Queries;
using Aban360.ClaimPool.Persistence.Features.Request.Queries.Contracts;
using Aban360.Common.ApplicationUser;
using Aban360.Common.BaseEntities;
using Aban360.Common.Db.Constants.Literals;
using Aban360.Common.Db.Services;
using Aban360.Common.Exceptions;
using Aban360.Common.Extensions;
using Aban360.Common.Literals;
using Aban360.InstallationPool.Domain.Features.Definition.Entities;
using Aban360.InstallationPool.Persistence.Features.Queries.Contracts;
using Aban360.NotificationPool.Application.Features.Sms;
using Aban360.ReportPool.Domain.Base;
using Aban360.UserPool.Application.Features.Auth.Services;
using Aban360.UserPool.Domain.Features.Auth.Dto.Queries;
using Aban360.UserPool.Domain.Features.Auth.Entities;
using Aban360.UserPool.Persistence.Constants.Enums;
using Aban360.UserPool.Persistence.Features.Auth.Queries.Contracts;
using DNTPersianUtils.Core;
using FluentValidation;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.Logging;

namespace Aban360.ClaimPool.Application.Features.Request.Services
{
    public record BrokerSmsInput(Guid Input, string MobileNumber);
    public record BrokerSmsDateInput(string ReferralDateJalali);
    public record BrokerSmsItem(int TrackNumber, string Outcome, string? ErrorMessage = null);
    public record BrokerSmsBatchResult(int Total, int Accepted, List<BrokerSmsItem> Items);

    public interface IRequestDisplayService
    {
        Task<MoshtrakDataOutputDto> DisplayRequestAsync(int trackNumber, CancellationToken cancellationToken);
        Task<MoshtrakDataOutputDto> DisplayRequestByTrackIdAsync(Guid trackId, IAppUser appUser, CancellationToken cancellationToken);
        Task<ReportOutput<TrackingKartableHeaderOutputDto, TrackingKartableDataOutputDto>> KartableRequestGetAllAsync(IAppUser currentUser, CancellationToken cancellationToken);
        Task<RequestBasicInfoDataOutputDto> RequestBasicInfoGetAsync(int trackNumber, IAppUser appUser, CancellationToken cancellationToken);
        Task<IEnumerable<PreviousRequestDataOutputDto>> PreviousRequestGetByBillIdAsync(string billId, CancellationToken cancellationToken);
        ICollection<NumericDictionary> KitCodeDictionaryGetAsync(CancellationToken cancellationToken);
        IEnumerable<StringDictionary> ReadingBlockListGetAsync(CancellationToken cancellationToken);
        Task<ToCalculationConfirmGetDto> ToCalulationConfirmAsync(Guid trackId, IAppUser appUser, CancellationToken cancellationToken);
        Task<ToSetAssessmentTimeGetDto> ToSetAssessmentTimeGetByTrackIdAsync(Guid trackId, IAppUser appUser, CancellationToken cancellationToken);
        Task<ToSetReAssessmentTimeGetDto> ToSetReAssessmentTimeGetByTrackIdAsync(Guid trackId, IAppUser appUser, CancellationToken cancellationToken);
        Task<BrokerInfoGetDto> DisplayBrokerInfoAsync(Guid trackId, IAppUser appUser, CancellationToken cancellationToken);
        Task<BrokerSmsBatchResult> SendBrokerSmsByDate(string date, IAppUser user, CancellationToken token);
        Task SendBrokerSms(Guid trackId, string? mobileNumber, IAppUser appUser, CancellationToken cancellationToken);
    }

    internal sealed class RequestDisplayService : IRequestDisplayService
    {
        private readonly IMoshtrakQueryService _moshtrakQueryService;
        private readonly ITrackingQueryService _trackingQueryService;
        private readonly IMoshtrakService _moshtrakService;
        private readonly ICommonZoneService _commonZoneService;
        private readonly IUserClaimQueryService _userClaimQueryService;
        private readonly ICommonMemberQueryService _commonMemberQueryService;
        private readonly IExaminationQueryService _assessmentQueryService;
        private readonly IMotherChildRequestService _motherChildRequestService;
        private readonly IAssessmentByZoneService _assessmentGetByZoneIdHandler;
        private readonly IUserRoleQueryService _userRoleQueryService;
        private readonly IEquipmentBrokerQueryService _equipmentBrokerQueryService;
        private readonly IEquipmentBrokerZoneQueryService _equipmentBrokerZoneQueryService;
        private readonly ISmsOldHandler _smsOldHandler;
        private readonly IOpLogCommandService _opLogCommandService;
        private readonly IValidator<ZoneIdAndTrackNumber> _validator;
        private static int _ToCalulationConfirmassessmentResultId = (int)RequestStatusEnum.SetExaminationResult;
        private static int _ToSetAssessmentTimeGetByTrackIdreaderRoleId = ReportLiterals.AssessmentRoleId;
        private static string _KartableRequestGetAlltitle = "کارتابل درخواست‌ها";
        private const string BrokerTestMobile = "09135742556";
        private readonly IBrokerSmsBatchStore _batchStore;
        private readonly ILogger<RequestDisplayService> _logger;
        public RequestDisplayService(IBrokerSmsBatchStore batchStore, IMoshtrakQueryService moshtrakQueryService, ITrackingQueryService trackingQueryService, IMoshtrakService moshtrakService, IValidator<ZoneIdAndTrackNumber> validator, ICommonZoneService commonZoneService, IUserClaimQueryService userClaimQueryService, ICommonMemberQueryService commonMemberQueryService, IExaminationQueryService assessmentQueryService, IMotherChildRequestService motherChildRequestService, IUserRoleQueryService userRoleQueryService, IAssessmentByZoneService assessmentGetByZoneIdHandler, IEquipmentBrokerQueryService equipmentBrokerQueryService, IEquipmentBrokerZoneQueryService equipmentBrokerZoneQueryService, ISmsOldHandler smsOldHandler, IOpLogCommandService opLogCommandService, ILogger<RequestDisplayService> logger)
        {
            _moshtrakQueryService = moshtrakQueryService;
            _moshtrakQueryService.NotNull(nameof(moshtrakQueryService));
            _trackingQueryService = trackingQueryService;
            _trackingQueryService.NotNull(nameof(trackingQueryService));
            _moshtrakService = moshtrakService;
            _moshtrakService.NotNull(nameof(moshtrakService));
            _validator = validator;
            _validator.NotNull(nameof(validator));
            _batchStore = batchStore;
            _logger = logger;
            _commonZoneService = commonZoneService;
            _commonZoneService.NotNull(nameof(commonZoneService));
            _userClaimQueryService = userClaimQueryService;
            _userClaimQueryService.NotNull(nameof(userClaimQueryService));
            _commonMemberQueryService = commonMemberQueryService;
            _commonMemberQueryService.NotNull(nameof(commonMemberQueryService));
            _assessmentQueryService = assessmentQueryService;
            _assessmentQueryService.NotNull(nameof(assessmentQueryService));
            _motherChildRequestService = motherChildRequestService;
            _motherChildRequestService.NotNull(nameof(motherChildRequestService));
            _userRoleQueryService = userRoleQueryService;
            _userRoleQueryService.NotNull(nameof(userRoleQueryService));
            _assessmentGetByZoneIdHandler = assessmentGetByZoneIdHandler;
            _assessmentGetByZoneIdHandler.NotNull(nameof(assessmentGetByZoneIdHandler));
            _equipmentBrokerQueryService = equipmentBrokerQueryService;
            _equipmentBrokerQueryService.NotNull(nameof(equipmentBrokerQueryService));
            _equipmentBrokerZoneQueryService = equipmentBrokerZoneQueryService;
            _equipmentBrokerZoneQueryService.NotNull(nameof(equipmentBrokerZoneQueryService));
            _smsOldHandler = smsOldHandler;
            _smsOldHandler.NotNull(nameof(smsOldHandler));
            _opLogCommandService = opLogCommandService;
            _opLogCommandService.NotNull(nameof(opLogCommandService));
        }

        public async Task<MoshtrakDataOutputDto> DisplayRequestAsync(int trackNumber, CancellationToken cancellationToken)
        {
            TrackingOutputDto trackingInfo = await _trackingQueryService.GetLatest(trackNumber);
            MoshtrakGetDto moshtrackSearch = new(trackingInfo.ZoneId, null, null, trackNumber);
            MoshtrakOutputDto moshtrakInfo = (await _moshtrakQueryService.Get(moshtrackSearch, MoshtrakSearchTypeEnum.ByTrackNumber)).FirstOrDefault();
            MoshtrakServiceDto sData = _moshtrakService.GetMoshtrakServiceDto(moshtrakInfo);
            IEnumerable<SelectionDto> companyServices = await _moshtrakService.GetMoshtrakCompanyServiceDto(sData, trackingInfo.ServiceGroupId);
            MoshtrakDataOutputDto moshtrakData = DisplayRequestGetMoshtrakData(moshtrakInfo, companyServices, trackingInfo);
            return moshtrakData;
        }

        private MoshtrakDataOutputDto DisplayRequestGetMoshtrakData(MoshtrakOutputDto input, IEnumerable<SelectionDto> companyServices, TrackingOutputDto trackingInfo)
        {
            return new MoshtrakDataOutputDto()
            {
                Id = input.Id,
                ZoneId = input.ZoneId,
                ZoneTitle = input.ZoneTitle,
                CustomerNumber = input.CustomerNumber,
                ReadingNumber = input.ReadingNumber,
                FirstName = input.FirstName,
                Surname = input.Surname,
                FatherName = input.FatherName,
                NationalCode = input.NationalCode,
                PhoneNumber = input.PhoneNumber,
                MobileNumber = input.MobileNumber,
                RequestDateJalali = input.RequestDateJalali,
                Address = input.Address,
                PostalCode = input.PostalCode,
                NeighbourBillId = input.NeighbourBillId,
                BillId = trackingInfo.BillId ?? string.Empty,
                TrackNumber = input.TrackNumber,
                UsageId = input.UsageId,
                UsageTitle = input.UsageTitle,
                IsRegistered = input.IsRegistered,
                BranchTypeId = input.BranchTypeId,
                BranchTypeTitle = input.BranchTypeTitle,
                Premises = input.Premises,
                ImprovementOverall = input.ImprovementOverall,
                ImprovementDomestic = input.ImprovementDomestic,
                ImprovementCommercial = input.ImprovementCommercial,
                OtherUnit = input.OtherUnit,
                DomesticUnit = input.DomesticUnit,
                CommercialUnit = input.CommercialUnit,
                ContractualCapacity = input.ContractualCapacity,
                Siphon100 = input.Siphon100,
                Siphon125 = input.Siphon125,
                Siphon150 = input.Siphon150,
                Siphon200 = input.Siphon200,
                MainSiphon = input.MainSiphon,
                CommonSiphon = input.CommonSiphon,
                MeterDiameterTitle = input.MeterDiameterTitle,
                MeterDiameterId = input.MeterDiameterId,
                DiscountTypeId = input.DiscountTypeId,
                DiscountTypeTitle = input.DiscountTypeTitle,
                DiscountCount = input.DiscountCount,
                IsSpecial = input.IsSpecial,
                CounterType = input.CounterType,
                NotificationNumber = input.NotificationMobile,
                Description = input.Description,
                HouseValue = input.HouseValue,
                IsNonPermanent = input.IsNonPermanent,
                BlockId = input.BlockId,
                BrokerId = input.BrokerId,
                ServiceGroupTitle = trackingInfo.ServiceGroupTitle,
                ServiceGroupId = trackingInfo.ServiceGroupId,
                CompanyServiceItems = companyServices
            };
        }

        public async Task<MoshtrakDataOutputDto> DisplayRequestByTrackIdAsync(Guid trackId, IAppUser appUser, CancellationToken cancellationToken)
        {
            var (trackingInfo, moshtrakInfo) = await GetTrackingMoshtrakInfo(trackId, appUser);
            MoshtrakServiceDto sData = _moshtrakService.GetMoshtrakServiceDto(moshtrakInfo);
            IEnumerable<SelectionDto> companyServices = await _moshtrakService.GetMoshtrakCompanyServiceDto(sData, trackingInfo.ServiceGroupId);
            MoshtrakDataOutputDto moshtrakData = DisplayRequestByTrackIdGetMoshtrakData(moshtrakInfo, companyServices, trackingInfo);
            return moshtrakData;
        }

        private MoshtrakDataOutputDto DisplayRequestByTrackIdGetMoshtrakData(MoshtrakOutputDto input, IEnumerable<SelectionDto> companyServices, TrackingOutputDto trackingInfo)
        {
            return new MoshtrakDataOutputDto()
            {
                Id = input.Id,
                ZoneId = input.ZoneId,
                ZoneTitle = input.ZoneTitle,
                CustomerNumber = input.CustomerNumber,
                ReadingNumber = input.ReadingNumber,
                FirstName = input.FirstName,
                Surname = input.Surname,
                FatherName = input.FatherName,
                NationalCode = input.NationalCode,
                PhoneNumber = input.PhoneNumber,
                MobileNumber = input.MobileNumber,
                RequestDateJalali = input.RequestDateJalali,
                Address = input.Address,
                PostalCode = input.PostalCode,
                NeighbourBillId = input.NeighbourBillId,
                BillId = trackingInfo.BillId ?? string.Empty,
                TrackNumber = input.TrackNumber,
                UsageId = input.UsageId,
                UsageTitle = input.UsageTitle,
                IsRegistered = input.IsRegistered,
                BranchTypeId = input.BranchTypeId,
                BranchTypeTitle = input.BranchTypeTitle,
                Premises = input.Premises,
                ImprovementOverall = input.ImprovementOverall,
                ImprovementDomestic = input.ImprovementDomestic,
                ImprovementCommercial = input.ImprovementCommercial,
                OtherUnit = input.OtherUnit,
                DomesticUnit = input.DomesticUnit,
                CommercialUnit = input.CommercialUnit,
                ContractualCapacity = input.ContractualCapacity,
                Siphon100 = input.Siphon100,
                Siphon125 = input.Siphon125,
                Siphon150 = input.Siphon150,
                Siphon200 = input.Siphon200,
                MainSiphon = input.MainSiphon,
                CommonSiphon = input.CommonSiphon,
                MeterDiameterTitle = input.MeterDiameterTitle,
                MeterDiameterId = input.MeterDiameterId,
                DiscountTypeId = input.DiscountTypeId,
                DiscountTypeTitle = input.DiscountTypeTitle,
                DiscountCount = input.DiscountCount,
                IsSpecial = input.IsSpecial,
                CounterType = input.CounterType,
                NotificationNumber = input.NotificationMobile,
                Description = input.Description,
                HouseValue = input.HouseValue,
                IsNonPermanent = input.IsNonPermanent,
                BlockId = input.BlockId,
                BrokerId = input.BrokerId,
                ServiceGroupTitle = trackingInfo.ServiceGroupTitle,
                ServiceGroupId = trackingInfo.ServiceGroupId,
                CompanyServiceItems = companyServices
            };
        }

        public async Task<ReportOutput<TrackingKartableHeaderOutputDto, TrackingKartableDataOutputDto>> KartableRequestGetAllAsync(IAppUser currentUser, CancellationToken cancellationToken)
        {
            IEnumerable<int> zoneIds = await _commonZoneService.GetMyZoneIds(currentUser);
            ICollection<UserClaim> userClaims = await _userClaimQueryService.Get(currentUser.UserId, ClaimType.RequestKartable);
            ICollection<int> userAccesskartables = userClaims.Where(u => u.ValidTo is null).Select(u => int.Parse(u.ClaimValue)).ToList();
            IEnumerable<TrackingKartableDataOutputDto> data = await _trackingQueryService.GetAllOpenRequest(zoneIds, userAccesskartables);
            TrackingKartableHeaderOutputDto header = new()
            {
                ZoneCount = data?.DistinctBy(d => d.ZoneId)?.Count() ?? 0,
                RequestCount = data?.Count() ?? 0,
                CurrentDateJalali = DateTime.Now.ToShortPersianDateString(),
                Title = _KartableRequestGetAlltitle,
            };
            return new ReportOutput<TrackingKartableHeaderOutputDto, TrackingKartableDataOutputDto>(_KartableRequestGetAlltitle, header, data);
        }

        public async Task<RequestBasicInfoDataOutputDto> RequestBasicInfoGetAsync(int trackNumber, IAppUser appUser, CancellationToken cancellationToken)
        {
            TrackingOutputDto latestTrackingInfo = await _trackingQueryService.GetLatest(trackNumber);
            await _commonZoneService.IsUserInZone(appUser, latestTrackingInfo.ZoneId);
            RequestBasicInfoGetDto basicInfo = await _moshtrakQueryService.GetBasicInfo(trackNumber, latestTrackingInfo.ZoneId);
            MoshtrakServiceDto moshtrakServiceDto = _moshtrakService.GetMoshtrakServiceDto(basicInfo);
            IEnumerable<SelectionDto> ServiceSelected = await _moshtrakService.GetMoshtrakCompanyServiceDto(moshtrakServiceDto, latestTrackingInfo.ServiceGroupId);
            return RequestBasicInfoGetGetResult(basicInfo, ServiceSelected);
        }

        private RequestBasicInfoDataOutputDto RequestBasicInfoGetGetResult(RequestBasicInfoGetDto inputDto, IEnumerable<SelectionDto> ServiceSelected)
        {
            return new RequestBasicInfoDataOutputDto()
            {
                RegionId = inputDto.RegionId,
                RegionTitle = inputDto.RegionTitle,
                ZoneId = inputDto.ZoneId,
                ZoneTitle = inputDto.ZoneTitle,
                FirstName = inputDto.FirstName,
                Surname = inputDto.Surname,
                FullName = inputDto.FullName,
                FatherName = inputDto.FatherName,
                BranchTypeId = inputDto.BranchTypeId,
                BranchTypeTitle = inputDto.BranchTypeTitle,
                CustomerNumber = inputDto.CustomerNumber,
                ReadingNumber = inputDto.ReadingNumber,
                TrackNumber = inputDto.TrackNumber,
                Address = inputDto.Address,
                PostalCode = inputDto.PostalCode,
                NationalCode = inputDto.NationalCode,
                Description = inputDto.Description,
                RequestDateJalali = inputDto.RequestDateJalali,
                RegisterDateJalali = inputDto.RegisterDateJalali,
                DiscountCount = inputDto.DiscountCount,
                DiscountTypeId = inputDto.DiscountTypeId,
                DiscountTypeTitle = inputDto.DiscountTypeTitle,
                PhoneNumber = inputDto.PhoneNumber,
                NeighbourBillId = inputDto.NeighbourBillId,
                ServiceGroupId = inputDto.ServiceGroupId,
                ServiceGroupTitle = inputDto.ServiceGroupTitle,
                PreviousStatusId = inputDto.PreviousStatusId,
                PreviousStatusTitle = inputDto.PreviousStatusTitle,
                PreviousStepDateJalali = inputDto.PreviousStepDateJalali,
                BillId = inputDto.BillId,
                PreviousTrackId = inputDto.PreviousTrackId,
                ServiceSelected = ServiceSelected
            };
        }

        public async Task<IEnumerable<PreviousRequestDataOutputDto>> PreviousRequestGetByBillIdAsync(string billId, CancellationToken cancellationToken)
        {
            ZoneIdAndCustomerNumber zoneIdAndCustomerNumber = await _commonMemberQueryService.Get(billId);
            IEnumerable<PreviousRequestGetDto> previousRequest = await _moshtrakQueryService.GetAllRequestByCustomerNumber(zoneIdAndCustomerNumber);
            ICollection<PreviousRequestDataOutputDto> result = new List<PreviousRequestDataOutputDto>();
            foreach (var item in previousRequest)
            {
                MoshtrakServiceDto sDto = _moshtrakService.GetMoshtrakServiceDto(item);
                IEnumerable<SelectionDto> companyService = await _moshtrakService.GetMoshtrakCompanyServiceDto(sDto, item.ServiceGroupId);
                IEnumerable<string> companyServiceTitles = companyService.Where(c => c.IsSelected).Select(c => c.Title);
                PreviousRequestDataOutputDto outPut = PreviousRequestGetByBillIdGeOutput(item, string.Join(", ", companyServiceTitles));
                result.Add(outPut);
            }

            return result;
        }

        private PreviousRequestDataOutputDto PreviousRequestGetByBillIdGeOutput(PreviousRequestGetDto input, string requestsTitle)
        {
            return new PreviousRequestDataOutputDto()
            {
                BillId = input.BillId,
                CustomerNumber = input.CustomerNumber,
                ZoneId = input.ZoneId,
                ZoneTitle = input.ZoneTitle,
                RegionId = input.RegionId,
                RegionTitle = input.RegionTitle,
                UsageId = input.UsageId,
                UsageTitle = input.UsageTitle,
                TrackNumber = input.TrackNumber,
                StringTrackNumber = input.StringTrackNumber,
                RequestDateJalali = input.RequestDateJalali,
                RegisterDateJalali = input.RegisterDateJalali,
                RequestsTitle = requestsTitle,
            };
        }

        public ICollection<NumericDictionary> KitCodeDictionaryGetAsync(CancellationToken cancellationToken) => GetKitCodeDictionary();

        internal static ICollection<NumericDictionary> GetKitCodeDictionary()
        {
            List<NumericDictionary> kitCodeDictionary = new()
            {
                new NumericDictionary(0, "ندارد"),
                new NumericDictionary(1, "بسته لوازم انشعاب قطر 1/2 اینچ دارای کنتور مولتی جت خشک (محفظه زمینی)"),
                new NumericDictionary(2, "بسته لوازم انشعاب قطر 3/4 اینچ دارای کنتور مولتی جت خشک (محفظه زمینی)"),
                new NumericDictionary(3, "بسته لوازم انشعاب قطر 1 اینچ دارای کنتور مولتی جت خشک (محفظه زمینی)"),
                new NumericDictionary(4, "بسته لوازم انشعاب قطر 1,1/2 اینچ دارای کنتور مولتی جت خشک (محفظه زمینی)"),
                new NumericDictionary(5, "بسته لوازم انشعاب قطر 1/2 اینچ دارای کنتور هوشمند (محفظه زمینی)"),
                new NumericDictionary(6, "بسته لوازم انشعاب قطر 3/4 اینچ دارای کنتور هوشمند (محفظه زمینی)"),
                new NumericDictionary(7, "بسته لوازم انشعاب قطر 1 اینچ دارای کنتور هوشمند (محفظه زمینی)"),
                new NumericDictionary(8, "بسته لوازم انشعاب قطر 1,1/2 اینچ دارای کنتور هوشمند (محفظه زمینی)"),
                new NumericDictionary(9, "بسته لوازم انشعاب قطر 1/2 اینچ دارای کنتور خشک (تابلو محفظه دیواری)"),
                new NumericDictionary(10, "بسته لوازم انشعاب قطر 3/4 اینچ دارای کنتور خشک (تابلو محفظه دیواری)"),
                new NumericDictionary(11, "بسته لوازم انشعاب قطر 1 اینچ دارای کنتور خشک (تابلو محفظه دیواری)"),
                new NumericDictionary(12, "بسته لوازم انشعاب قطر 1/2 اینچ دارای کنتور خشک کنتوری برای 2 واحد (تابلو محفظه دیواری)"),
                new NumericDictionary(13, "بسته لوازم انشعاب قطر 3/4 اینچ دارای کنتور خشک کنتوری برای 3 واحد (تابلو محفظه دیواری)"),
                new NumericDictionary(14, "بسته لوازم انشعاب قطر 3/4 اینچ دارای کنتور خشک کنتوری برای 4 واحد (تابلو محفظه دیواری)"),
                new NumericDictionary(15, "بسته لوازم انشعاب قطر 1/2 اینچ دارای کنتور خشک کنتوری برای 2 واحد (محفظه زمینی)"),
                new NumericDictionary(16, "بسته لوازم انشعاب قطر 1/2 اینچ دارای کنتور خشک کنتوری برای 3 واحد (محفظه زمینی)"),
                new NumericDictionary(17, "بسته لوازم انشعاب قطر 3/4 اینچ دارای کنتور خشک کنتوری برای 4 واحد (محفظه زمینی)"),
            };
            return kitCodeDictionary;
        }

        public IEnumerable<StringDictionary> ReadingBlockListGetAsync(CancellationToken cancellationToken)
        {
            return [new StringDictionary("ندارد", "ندارد"), new StringDictionary("A", "A"), new StringDictionary("B", "B"), new StringDictionary("C", "C"), new StringDictionary("D", "D"), new StringDictionary("E", "E"), new StringDictionary("F", "F"), new StringDictionary("G", "G"), new StringDictionary("H", "H"), new StringDictionary("I", "I"), new StringDictionary("J", "J"), new StringDictionary("K", "K"), new StringDictionary("L", "L"), new StringDictionary("M", "M"), new StringDictionary("N", "N")];
        }

        public async Task<ToCalculationConfirmGetDto> ToCalulationConfirmAsync(Guid trackId, IAppUser appUser, CancellationToken cancellationToken)
        {
            var (trackingInfo, moshtrakInfo) = await GetTrackingMoshtrakInfo(trackId, appUser);
            TrackingOutputDto? latestAssessmentResult = await _trackingQueryService.GetLatest(trackingInfo.TrackNumber, _ToCalulationConfirmassessmentResultId, false);
            AssessmentDataOutputDto? assessmentInfo = latestAssessmentResult is null ? null : await _assessmentQueryService.GetByTrackId(latestAssessmentResult.TrackId, true);
            await _commonZoneService.IsUserInZone(appUser, trackingInfo.ZoneId);
            MoshtrakServiceDto sData = _moshtrakService.GetMoshtrakServiceDto(moshtrakInfo);
            IEnumerable<SelectionDto> companyServices = await _moshtrakService.GetMoshtrakCompanyServiceDto(sData, trackingInfo.ServiceGroupId);
            ToCalculationConfirmGetDto moshtrakData = ToCalulationConfirmGetData(moshtrakInfo, companyServices, trackingInfo, assessmentInfo);
            return moshtrakData;
        }

        private ToCalculationConfirmGetDto ToCalulationConfirmGetData(MoshtrakOutputDto moshtrakInfo, IEnumerable<SelectionDto> companyServices, TrackingOutputDto trackingInfo, AssessmentDataOutputDto? assessmentInfo)
        {
            return new ToCalculationConfirmGetDto()
            {
                ZoneId = moshtrakInfo.ZoneId,
                ZoneTitle = moshtrakInfo.ZoneTitle,
                CustomerNumber = moshtrakInfo.CustomerNumber,
                BillId = trackingInfo.BillId ?? string.Empty,
                ReadingNumber = moshtrakInfo.ReadingNumber,
                FirstName = moshtrakInfo.FirstName,
                Surname = moshtrakInfo.Surname,
                FatherName = moshtrakInfo.FatherName,
                NationalCode = moshtrakInfo.NationalCode,
                PhoneNumber = moshtrakInfo.PhoneNumber,
                MobileNumber = moshtrakInfo.MobileNumber,
                RequestDateJalali = moshtrakInfo.RequestDateJalali,
                Address = moshtrakInfo.Address,
                PostalCode = moshtrakInfo.PostalCode,
                NeighbourBillId = moshtrakInfo.NeighbourBillId,
                TrackNumber = moshtrakInfo.TrackNumber,
                UsageId = moshtrakInfo.UsageId,
                UsageTitle = moshtrakInfo.UsageTitle,
                IsRegistered = moshtrakInfo.IsRegistered,
                BranchTypeId = moshtrakInfo.BranchTypeId,
                BranchTypeTitle = moshtrakInfo.BranchTypeTitle,
                Premises = moshtrakInfo.Premises,
                ImprovementOverall = moshtrakInfo.ImprovementOverall,
                ImprovementDomestic = moshtrakInfo.ImprovementDomestic,
                ImprovementCommercial = moshtrakInfo.ImprovementCommercial,
                OtherUnit = moshtrakInfo.OtherUnit,
                DomesticUnit = moshtrakInfo.DomesticUnit,
                CommercialUnit = moshtrakInfo.CommercialUnit,
                SewageOtherUnit = moshtrakInfo.SewageOtherUnit,
                SewageDomesticUnit = moshtrakInfo.SewageDomesticUnit,
                SewageCommercialUnit = moshtrakInfo.SewageCommercialUnit,
                TotalUnit = moshtrakInfo.OtherUnit + moshtrakInfo.DomesticUnit + moshtrakInfo.CommercialUnit,
                ContractualCapacity = moshtrakInfo.ContractualCapacity,
                SewageContractualCapacity = moshtrakInfo.SewageContractualCapacity,
                Siphon100 = moshtrakInfo.Siphon100,
                Siphon125 = moshtrakInfo.Siphon125,
                Siphon150 = moshtrakInfo.Siphon150,
                Siphon200 = moshtrakInfo.Siphon200,
                MainSiphon = moshtrakInfo.MainSiphon,
                CommonSiphon = moshtrakInfo.CommonSiphon,
                MeterDiameterTitle = moshtrakInfo.MeterDiameterTitle,
                MeterDiameterId = moshtrakInfo.MeterDiameterId,
                DiscountTypeId = moshtrakInfo.DiscountTypeId,
                DiscountTypeTitle = moshtrakInfo.DiscountTypeTitle,
                DiscountCount = moshtrakInfo.DiscountCount,
                IsSpecial = moshtrakInfo.IsSpecial,
                CounterType = moshtrakInfo.CounterType,
                CounterTypeTitle = moshtrakInfo.CounterTypeTitle,
                NotificationNumber = moshtrakInfo.NotificationMobile,
                Description = moshtrakInfo.Description,
                HouseValue = moshtrakInfo.HouseValue,
                IsNonPermanent = moshtrakInfo.IsNonPermanent,
                BlockId = moshtrakInfo.BlockId,
                BrokerId = moshtrakInfo.BrokerId,
                KitId = moshtrakInfo.KitId,
                ServiceGroupTitle = trackingInfo.ServiceGroupTitle,
                ServiceGroupId = trackingInfo.ServiceGroupId,
                AssessmentCode = assessmentInfo?.AssessmentCode ?? null,
                AssessmentDateJalali = assessmentInfo?.AssessmentDateJalali ?? null,
                AssessmentMobile = assessmentInfo?.AssessmentMobile ?? null,
                AssessmentName = assessmentInfo?.AssessmentName ?? null,
                SelectedServices = companyServices,
            };
        }

        public async Task<ToSetAssessmentTimeGetDto> ToSetAssessmentTimeGetByTrackIdAsync(Guid trackId, IAppUser appUser, CancellationToken cancellationToken)
        {
            var (trackingInfo, moshtrakInfo) = await GetTrackingMoshtrakInfo(trackId, appUser);
            //IEnumerable<StringDictionary> assessmentsList = await _assessmentGetByZoneIdHandler.Handle(moshtrakInfo.ZoneId, cancellationToken);
            ICollection<UserQueryDto> readerInfoList = await _userRoleQueryService.GetByZone(_ToSetAssessmentTimeGetByTrackIdreaderRoleId, moshtrakInfo.ZoneId);
            IEnumerable<StringDictionary> assessmentsList = readerInfoList.Select(x => new StringDictionary(x.Username, x.DisplayName)).ToList();
            MoshtrakServiceDto moshtrakServiceDto = _moshtrakService.GetMoshtrakServiceDto(moshtrakInfo);
            IEnumerable<NumericDictionary> serviceSelected = await _moshtrakService.GetServicesSelectedDto(moshtrakServiceDto, trackingInfo.ServiceGroupId);

            ToSetAssessmentTimeGetDto result = new()
            {
                RegionId = moshtrakInfo.RegionId,
                RegionTitle = moshtrakInfo.RegionTitle,
                ZoneId = moshtrakInfo.ZoneId,
                ZoneTitle = moshtrakInfo.ZoneTitle,
                TrackId = trackingInfo.TrackId,
                TrackNumber = trackingInfo.TrackNumber,
                BillId = trackingInfo.BillId ?? string.Empty,
                NeighbourBillId = moshtrakInfo.NeighbourBillId ?? string.Empty,
                NationalCode = moshtrakInfo.NeighbourBillId,
                Address = moshtrakInfo.Address,
                NotificationNumber = moshtrakInfo.NotificationMobile,
                MobileNumber = moshtrakInfo.MobileNumber,
                FirstName = moshtrakInfo.FirstName,
                Surname = moshtrakInfo.Surname,
                AssessmentsList = assessmentsList,
                ServiceSelected = serviceSelected,
            };
            return result;
        }

        public async Task<ToSetReAssessmentTimeGetDto> ToSetReAssessmentTimeGetByTrackIdAsync(Guid trackId, IAppUser appUser, CancellationToken cancellationToken)
        {
            var (trackingInfo, moshtrakInfo) = await GetTrackingMoshtrakInfo(trackId, appUser);
            IEnumerable<StringDictionary> assessmentsList = await _assessmentGetByZoneIdHandler.AssessmentGetByZoneIdAsync(appUser, cancellationToken);
            MoshtrakServiceDto moshtrakServiceDto = _moshtrakService.GetMoshtrakServiceDto(moshtrakInfo);
            IEnumerable<NumericDictionary> serviceSelected = await _moshtrakService.GetServicesSelectedDto(moshtrakServiceDto, trackingInfo.ServiceGroupId);
            ToSetReAssessmentTimeGetDto result = new()
            {
                RegionId = moshtrakInfo.RegionId,
                RegionTitle = moshtrakInfo.RegionTitle,
                ZoneId = moshtrakInfo.ZoneId,
                ZoneTitle = moshtrakInfo.ZoneTitle,
                TrackId = trackingInfo.TrackId,
                TrackNumber = trackingInfo.TrackNumber,
                BillId = trackingInfo.BillId ?? string.Empty,
                NeighbourBillId = moshtrakInfo.NeighbourBillId ?? string.Empty,
                NationalCode = moshtrakInfo.NeighbourBillId,
                Address = moshtrakInfo.Address,
                NotificationNumber = moshtrakInfo.NotificationMobile,
                MobileNumber = moshtrakInfo.MobileNumber,
                FirstName = moshtrakInfo.FirstName,
                Surname = moshtrakInfo.Surname,
                AssessmentsList = assessmentsList,
                ServiceSelected = serviceSelected,
            };
            return result;
        }

        public async Task<BrokerInfoGetDto> DisplayBrokerInfoAsync(Guid trackId, IAppUser appUser, CancellationToken cancellationToken)
        {
            var (trackingInfo, moshtrakInfo) = await GetTrackingMoshtrakInfo(trackId, appUser);
            MoshtrakServiceDto moshtrakServiceDto = _moshtrakService.GetMoshtrakServiceDto(moshtrakInfo);
            IEnumerable<NumericDictionary> serviceSelected = await _moshtrakService.GetServicesSelectedDto(moshtrakServiceDto, trackingInfo.ServiceGroupId);
            ICollection<NumericDictionary> kitsList = KitCodeDictionaryGetAsync(cancellationToken);
            EquipmentBrokerZone brokerInfo = await GetBrokerInfo(moshtrakInfo.BrokerId, moshtrakInfo.ZoneId);

            BrokerInfoGetDto result = new()
            {
                RegionId = moshtrakInfo.RegionId,
                RegionTitle = moshtrakInfo.RegionTitle,
                ZoneId = moshtrakInfo.ZoneId,
                ZoneTitle = moshtrakInfo.ZoneTitle,
                TrackId = trackingInfo.TrackId,
                TrackNumber = trackingInfo.TrackNumber,
                BillId = trackingInfo.BillId ?? string.Empty,
                NeighbourBillId = moshtrakInfo.NeighbourBillId ?? string.Empty,
                NationalCode = moshtrakInfo.NeighbourBillId,
                Address = moshtrakInfo.Address,
                NotificationNumber = moshtrakInfo.NotificationMobile ?? moshtrakInfo.MobileNumber,
                MobileNumber = moshtrakInfo.MobileNumber,
                FirstName = moshtrakInfo.FirstName,
                Surname = moshtrakInfo.Surname,
                Siphon100 = moshtrakInfo.Siphon100,
                Siphon125 = moshtrakInfo.Siphon125,
                Siphon150 = moshtrakInfo.Siphon150,
                Siphon200 = moshtrakInfo.Siphon200,
                MainSiphon = moshtrakInfo.MainSiphon,
                CommonSiphon = moshtrakInfo.CommonSiphon,
                MeterDiameterTitle = moshtrakInfo.MeterDiameterTitle,
                MeterDiameterId = moshtrakInfo.MeterDiameterId,
                KitId = moshtrakInfo.KitId,
                KitTitle = kitsList?.Where(k => k.Id == moshtrakInfo.KitId)?.FirstOrDefault()?.Title ?? string.Empty,
                CounterType = moshtrakInfo.CounterType,
                CounterTypeTitle = moshtrakInfo.CounterTypeTitle,
                BrokerId = brokerInfo.EquipmentBroker.Id,
                BrokerTitle = brokerInfo.EquipmentBroker.Title,
                ServiceSelected = serviceSelected,
            };
            return result;
        }

        public async Task SendBrokerSms(Guid trackId, string? mobileNumber, IAppUser appUser, CancellationToken cancellationToken)
        {
            string mobile = SmsRecipient.Normalize(mobileNumber)
                ?? throw new InvalidTrackingException("شماره همراه گیرنده پیامک ارجاع به کارگزار نامعتبر است.");

            (TrackingOutputDto trackingInfo, MoshtrakOutputDto moshtrakInfo) = await GetTrackingMoshtrakInfo(trackId, appUser);
            if (trackingInfo.StatusId != (int)RequestStatusEnum.RefferedToEquipment)
            {
                throw new InvalidTrackingException(ExceptionLiterals.InvalidStatusId);
            }

            string sms = await BuildBrokerSms(trackingInfo, moshtrakInfo);
            await _smsOldHandler.Send(mobile, sms, trackId);
            string opLogText = string.Format(OpLogLiterals.RequestBrokerResendSms, trackingInfo.TrackNumber, trackingInfo.BillId, SmsRecipient.Mask(mobile));
            await _opLogCommandService.Insert(opLogText, appUser);
        }
        private async Task<string> BuildBrokerSms(TrackingOutputDto trackingInfo, MoshtrakOutputDto moshtrakInfo)
        {
            EquipmentBrokerZone? equipmentBrokerZoneInfo = await GetBrokerInfo(moshtrakInfo.BrokerId, trackingInfo.ZoneId);
            string? apiUrl = equipmentBrokerZoneInfo.EquipmentBroker?.ApiUrl;
            if (string.IsNullOrWhiteSpace(apiUrl))
                throw new InvalidTrackingException("آدرس خرید تجهیزات کارگزار تعریف نشده است.");
            if (equipmentBrokerZoneInfo.EquipmentBrokerId == 3 && moshtrakInfo.KitId <= 0)
            {
                throw new InvalidTrackingException(ExceptionLiterals.InvalidZeroKitCode);
            }

            string packId = GetPackId(moshtrakInfo.MeterDiameterId, moshtrakInfo.CounterType);
            string link = apiUrl
                .Replace("your-packId", packId)
                .Replace("your-trackNumber", trackingInfo.TrackNumber.ToString())
                .Replace("your-kit-code", moshtrakInfo.KitId.ToString());

            return string.Format(SmsTemplates.RequestBrokerReffer, moshtrakInfo.ZoneTitle, moshtrakInfo.FullName, trackingInfo.BillId, link, Environment.NewLine);

        }

        public async Task<BrokerSmsBatchResult> SendBrokerSmsByDate(string date, IAppUser user, CancellationToken token)
        {
            if (!user.IsAdmin)
                throw new AccessZoneException(ExceptionLiterals.NotAccessZone);
            if (!ValidReferralDate(date))
                throw new InvalidTrackingException(ExceptionLiterals.InvalidDate);

            token.ThrowIfCancellationRequested();
            int[] zones = (await _commonZoneService.GetMyZoneIds(user)).Distinct().ToArray();
            List<BrokerSmsItem> items = [];
            if (zones.Length == 0)
                return new(0, 0, items);

            const int status = (int)RequestStatusEnum.RefferedToEquipment;
            IEnumerable<int> numbers = await _batchStore.Find(date, status, zones, token);
            foreach (int number in numbers.Distinct())
            {
                token.ThrowIfCancellationRequested();
                try
                {
                    TrackingOutputDto latest = await _trackingQueryService.GetLatest(number);
                    if (!zones.Contains(latest.ZoneId))
                        items.Add(new(number, "NoLongerEligible", "ناحیه آخرین مرحله درخواست خارج از نواحی مجاز کاربر است."));
                    else if (latest.StatusId != status)
                        items.Add(new(number, "NoLongerEligible", $"آخرین وضعیت درخواست {latest.StatusId} ({latest.StatusTitle}) است؛ وضعیت مورد انتظار {status} است."));
                    else if (latest.InsertDateJalali != date)
                        items.Add(new(number, "NoLongerEligible", $"تاریخ آخرین مرحله {latest.InsertDateJalali} است و با تاریخ انتخابی {date} مطابقت ندارد."));
                    else
                        items.Add(await ResendReferral(latest, user, token));
                }
                catch (Exception exception) when (!token.IsCancellationRequested)
                {
                    items.Add(new(number, "PreparationFailed", DescribeBrokerSmsFailure(number, "دریافت آخرین مرحله درخواست", exception)));
                }
            }
            return new(items.Count, items.Count(item => item.Outcome is "Accepted" or "AcceptedLogFailed" or "AcceptedAuditFailed"), items);
        }

        private async Task<BrokerSmsItem> ResendReferral(TrackingOutputDto tracking, IAppUser user, CancellationToken token)
        {
            int number = tracking.TrackNumber;
            const string mobile = BrokerTestMobile;
            string sms;
            string stage = "دریافت اطلاعات درخواست از moshtrak";
            try
            {
                MoshtrakGetDto search = new(tracking.ZoneId, null, null, number);
                MoshtrakOutputDto[] requests = (await _moshtrakQueryService.Get(search, MoshtrakSearchTypeEnum.ByTrackNumber, true)).ToArray();
                if (requests.Length > 1)
                    throw new InvalidTrackingException($"برای این شماره پیگیری {requests.Length} رکورد یافت شد؛ انتظار یک رکورد وجود دارد.");
                MoshtrakOutputDto? request = requests.SingleOrDefault();
                if (request is null)
                    return new(number, "InvalidBrokerData", "اطلاعات درخواست در moshtrak یافت نشد.");
                if (!request.HasBroker)
                    return new(number, "InvalidBrokerData", $"کارگزار درخواست مشخص نشده است (BrokerId={request.BrokerId}).");
                if (request.KitId <= 0)
                    return new(number, "InvalidBrokerData", $"کد کیت تجهیزات نامعتبر است (KitId={request.KitId}).");

                stage = "تهیه متن و لینک خرید تجهیزات پیامک کارگزار";
                sms = await BuildBrokerSms(tracking, request);
                token.ThrowIfCancellationRequested();
                stage = "ثبت رزرو ارسال در dbo.BrokerSmsResend";
                if (!await _batchStore.Reserve(tracking.InsertDateJalali, number, tracking.TrackId,
                    tracking.StatusId, user.UserId, token))
                    return new(number, "AlreadyReservedOrInactive", "ارسال برای این درخواست و تاریخ قبلاً ثبت شده یا مرحله درخواست دیگر فعال نیست.");
            }
            catch (Exception exception) when (!token.IsCancellationRequested)
            {
                return new(number, "PreparationFailed", DescribeBrokerSmsFailure(number, stage, exception));
            }

            string outcome = "SendUnknown";
            string? errorMessage = null;
            try
            {
                await _smsOldHandler.Send(mobile, sms, tracking.TrackId);
                outcome = "AcceptedLogFailed";
                await _opLogCommandService.Insert(string.Format(OpLogLiterals.RequestBrokerResendSms,
                    tracking.TrackNumber, tracking.BillId, mobile), user);
                outcome = "Accepted";
            }
            catch (Exception exception)
            {
                // Preserve the last confirmed stage. Never repeat an external send on a logging failure.
                stage = outcome == "SendUnknown" ? "ارسال پیامک به سرویس پیامک" : "ثبت OpLog پس از پذیرش پیامک";
                errorMessage = DescribeBrokerSmsFailure(number, stage, exception);
            }
            try
            {
                await _batchStore.Complete(tracking.TrackId, outcome);
                return new(number, outcome, errorMessage);
            }
            catch (Exception exception)
            {
                string auditError = DescribeBrokerSmsFailure(number, "ثبت نتیجه ارسال در dbo.BrokerSmsResend", exception);
                return new(number, outcome == "Accepted" ? "AcceptedAuditFailed" : outcome,
                    errorMessage is null ? auditError : $"{errorMessage} | {auditError}");
            }
        }

        private string DescribeBrokerSmsFailure(int trackNumber, string stage, Exception exception)
        {
            // Do not expose connection strings, URLs containing credentials or provider responses in the API.
            if (exception is HttpRequestException)
                _logger.LogError("Broker SMS failed for request {TrackNumber} at {Stage}: {ExceptionType}, HTTP {StatusCode}.",
                    trackNumber, stage, exception.GetType().Name, ((HttpRequestException)exception).StatusCode);
            else
                _logger.LogError(exception, "Broker SMS failed for request {TrackNumber} at {Stage}.", trackNumber, stage);

            string detail = exception switch
            {
                BaseException businessException => businessException.Message,
                SqlException sqlException => sqlException.Number switch
                {
                    208 => "SQL Server 208: جدول یا شیء مورد نیاز در دیتابیس وجود ندارد یا قابل مشاهده نیست.",
                    229 => "SQL Server 229: دسترسی لازم به جدول یا عملیات وجود ندارد.",
                    -2 => "SQL Server -2: مهلت اجرای دستور دیتابیس به پایان رسید.",
                    1205 => "SQL Server 1205: تراکنش به علت بن‌بست دیتابیس متوقف شد.",
                    2601 or 2627 => $"SQL Server {sqlException.Number}: نقض محدودیت یکتایی رکورد.",
                    _ => $"خطای SQL Server با کد {sqlException.Number}؛ جزئیات در لاگ سرور ثبت شد."
                },
                HttpRequestException httpException when httpException.StatusCode.HasValue => $"سرویس پیامک پاسخ HTTP {(int)httpException.StatusCode.Value} ({httpException.StatusCode.Value}) داد.",
                HttpRequestException => "ارتباط با سرویس پیامک ناموفق بود؛ نتیجه پذیرش پیامک مشخص نیست.",
                TimeoutException or TaskCanceledException => "مهلت اجرای عملیات به پایان رسید یا عملیات لغو شد.",
                _ => $"{exception.GetType().Name}؛ جزئیات خطا در لاگ سرور ثبت شد."
            };
            return $"{stage}: {detail}";
        }

        private static bool ValidReferralDate(string date)
        {
            if (date is null || !System.Text.RegularExpressions.Regex.IsMatch(date, @"\A[0-9]{4}/[0-9]{2}/[0-9]{2}\z"))
                return false;
            try
            {
                System.Globalization.PersianCalendar calendar = new();
                DateTime day = calendar.ToDateTime(int.Parse(date[..4]), int.Parse(date[5..7]), int.Parse(date[8..]), 0, 0, 0, 0);
                return day <= DateTime.Today;
            }
            catch (ArgumentOutOfRangeException)
            {
                return false;
            }
        }

        private async Task<EquipmentBrokerZone> GetBrokerInfo(int brokerId, int zoneId)
        {
            if (brokerId <= 0)
            {
                throw new InvalidTrackingException(ExceptionLiterals.WithoutBroker);
            }
            EquipmentBrokerZone? brokerInfo = await _equipmentBrokerZoneQueryService.GetByZoneId(zoneId);
            if (brokerInfo is null)
            {
                throw new InvalidTrackingException(ExceptionLiterals.NotFoundEquipmentBrokerZoneInfo);
            }

            return brokerInfo;
        }
        private async Task<(TrackingOutputDto, MoshtrakOutputDto)> GetTrackingMoshtrakInfo(Guid trackId, IAppUser appUser)
        {
            TrackingOutputDto trackingInfo = await _trackingQueryService.Get(trackId);
            await _commonZoneService.IsUserInZone(appUser, trackingInfo.ZoneId);
            MoshtrakOutputDto moshtrakInfo = (await _moshtrakQueryService.Get(new MoshtrakGetDto(trackingInfo.ZoneId, null, null, trackingInfo.TrackNumber), MoshtrakSearchTypeEnum.ByTrackNumber, true)).FirstOrDefault();

            return (trackingInfo, moshtrakInfo);
        }
        private string GetPackId(int meterDiameterId, int counterType)
        {
            var _counterSmart = 2;
            var _counterOrdinary = 1;
            if (counterType == 0)
            {
                counterType = _counterOrdinary;
            }
            if (counterType == _counterSmart && meterDiameterId == 5)//  1.5
            {
                return "kit-9";
            }
            if (counterType == _counterSmart && meterDiameterId == 4)//  1.2
            {
                return "kit-9";
            }
            if (counterType == _counterSmart && meterDiameterId == 3)//  1
            {
                return "kit-8";
            }
            if (counterType == _counterSmart && meterDiameterId == 2)//  3/4
            {
                return "kit-7";
            }
            if (counterType == _counterSmart && meterDiameterId == 1)//  1/2
            {
                return "kit-6";
            }
            //ordinary
            if (counterType == _counterOrdinary && meterDiameterId == 1) // 1/2
            {
                return "kit-1";
            }
            if (counterType == _counterOrdinary && meterDiameterId == 2) // 3/4
            {
                return "kit-2";
            }
            if (counterType == _counterOrdinary && meterDiameterId == 3) // 1
            {
                return "kit-3";
            }
            if (counterType == _counterOrdinary && meterDiameterId == 4) // 1.2
            {
                return "kit-4";
            }
            if (counterType == _counterOrdinary && meterDiameterId == 5) // 1.5
            {
                return "kit-4";
            }
            if (counterType == _counterOrdinary && meterDiameterId == 6) // 2
            {
                return "kit-5";
            }
            throw new InvalidTrackingException(ExceptionLiterals.NotFoundPackId);
        }
    }
}
