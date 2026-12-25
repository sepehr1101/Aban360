using Aban360.ClaimPool.Application.Features.Request.Handler.Commands.Create.Implementations;
using Aban360.ClaimPool.Domain.Constants;
using Aban360.ClaimPool.Domain.Features.Request.Dto.Commands;
using Aban360.ClaimPool.Domain.Features.Request.Dto.Queries;
using Aban360.ClaimPool.Persistence.Features.Request.Queries.Contracts;
using Aban360.Common.ApplicationUser;
using Aban360.Common.BaseEntities;
using Aban360.Common.Db.Services;
using Aban360.Common.Extensions;
using FluentValidation;
using Aban360.ClaimPool.Application.Features.Request.Handler.Queries.Implementations;

namespace BeforeServiceOperations19.Aban360.ClaimPool.Application.Features.Request.Handler.Queries.Implementations
{
    public interface IDisplayRequestByTrackIdHandler
    {
        Task<MoshtrakDataOutputDto> Handle(Guid trackId, IAppUser appUser, CancellationToken cancellationToken);
    }

    internal sealed class DisplayRequestByTrackIdHandler : IDisplayRequestByTrackIdHandler
    {
        private readonly IMoshtrakQueryService _moshtrakQueryService;
        private readonly ITrackingQueryService _trackingQueryService;
        private readonly ICommonZoneService _commonZoneService;
        private readonly IMoshtrakService _moshtrakService;
        public DisplayRequestByTrackIdHandler(IMoshtrakQueryService moshtrakQueryService, ITrackingQueryService trackingQueryService, ICommonZoneService commonZoneService, IMoshtrakService moshtrakService)
        {
            _moshtrakQueryService = moshtrakQueryService;
            _moshtrakQueryService.NotNull(nameof(moshtrakQueryService));
            _trackingQueryService = trackingQueryService;
            _trackingQueryService.NotNull(nameof(trackingQueryService));
            _commonZoneService = commonZoneService;
            _commonZoneService.NotNull(nameof(commonZoneService));
            _moshtrakService = moshtrakService;
            _moshtrakService.NotNull(nameof(moshtrakService));
        }

        public async Task<MoshtrakDataOutputDto> Handle(Guid trackId, IAppUser appUser, CancellationToken cancellationToken)
        {
            TrackingOutputDto trackingInfo = await _trackingQueryService.Get(trackId);
#if REVIEWED_OPERATIONS19
            // The shared tracking lookup checks zone access before reading customer data (19c48c37a).
            await _commonZoneService.IsUserInZone(appUser, trackingInfo.ZoneId);
#endif
            MoshtrakGetDto moshtrackSearch = new(trackingInfo.ZoneId, null, null, trackingInfo.TrackNumber);
            MoshtrakOutputDto moshtrakInfo = (await _moshtrakQueryService.Get(moshtrackSearch, MoshtrakSearchTypeEnum.ByTrackNumber)).FirstOrDefault();
#if REVIEWED_OPERATIONS19
            MoshtrakServiceDto sData = _moshtrakService.GetMoshtrakServiceDto(moshtrakInfo);
#else
            await _commonZoneService.IsUserInZone(appUser, trackingInfo.ZoneId);
            MoshtrakServiceDto sData = GetSDto(moshtrakInfo);
#endif
            IEnumerable<SelectionDto> companyServices = await _moshtrakService.GetMoshtrakCompanyServiceDto(sData, trackingInfo.ServiceGroupId);
            MoshtrakDataOutputDto moshtrakData = GetMoshtrakData(moshtrakInfo, companyServices, trackingInfo);
            return moshtrakData;
        }

        private MoshtrakServiceDto GetSDto(MoshtrakOutputDto input)
        {
            return new MoshtrakServiceDto()
            {
                s0 = input.s0,
                s1 = input.s1,
                s2 = input.s2,
                s3 = input.s3,
                s4 = input.s4,
                s5 = input.s5,
                s8 = input.s8,
                s9 = input.s9,
                s10 = input.s10,
                s11 = input.s11,
                s12 = input.s12,
                s13 = input.s13,
                s14 = input.s14,
                s15 = input.s15,
                s16 = input.s16,
                s17 = input.s17,
                s18 = input.s18,
                s19 = input.s19,
                s20 = input.s20,
                s21 = input.s21,
                s22 = input.s22,
                s23 = input.s23,
                s24 = input.s24,
                s25 = input.s25,
                s26 = input.s26,
                s27 = input.s27,
                s28 = input.s28,
                s29 = input.s29,
                s30 = input.s30,
                s31 = input.s31,
                s32 = input.s32,
                s33 = input.s33,
                s34 = input.s34,
                s35 = input.s35,
                s36 = input.s36,
                s37 = input.s37,
                s38 = input.s38,
                s39 = input.s39,
                s40 = input.s40,
                s41 = input.s41,
                s42 = input.s42,
                s43 = input.s43,
                s44 = input.s44,
                s45 = input.s45,
                s46 = input.s46,
                s47 = input.s47,
                s48 = input.s48,
            };
        }

        private MoshtrakDataOutputDto GetMoshtrakData(MoshtrakOutputDto input, IEnumerable<SelectionDto> companyServices, TrackingOutputDto trackingInfo)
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
    }
}
