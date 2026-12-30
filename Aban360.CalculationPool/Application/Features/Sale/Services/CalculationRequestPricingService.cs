using Aban360.CalculationPool.Application.Features.Sale.Handlers.Queries.Contracts;
using Aban360.CalculationPool.Application.Features.Sale.Helpers;
using Aban360.CalculationPool.Domain.Constants;
using Aban360.CalculationPool.Domain.Features.Sale.Dto.Input;
using Aban360.CalculationPool.Domain.Features.Sale.Dto.Output;
using Aban360.ClaimPool.Application.Features.Request.Handler.Commands.Create.Implementations;
using Aban360.ClaimPool.Domain.Constants;
using Aban360.ClaimPool.Domain.Features.Request.Dto.Commands;
using Aban360.ClaimPool.Domain.Features.Request.Dto.Queries;
using Aban360.ClaimPool.Persistence.Features.Land.Queries.Contracts;
using Aban360.ClaimPool.Persistence.Features.Request.Commands.Implementations;
using Aban360.ClaimPool.Persistence.Features.Request.Queries.Contracts;
using Aban360.ClaimPool.Persistence.Features.Request.Queries.Implementations;
using Aban360.Common.BaseEntities;
using Aban360.Common.Db.Dapper;
using Aban360.Common.Db.Services;
using Aban360.Common.Exceptions;
using Aban360.Common.Extensions;
using Aban360.Common.Literals;
using Aban360.OldCalcPool.Application.Features.Processing.Helpers;
using Aban360.ReportPool.Domain.Base;
using DNTPersianUtils.Core;
using Microsoft.Extensions.Configuration;
using System.Data;

namespace Aban360.CalculationPool.Application.Features.Sale.Services;
public interface ICalculationRequestPricingService
{
    Task<ReportOutput<SaleAndAfterSaleHeaderOutputDto, SaleAndAfterSaleDataOutputDto>> CalculationRequestAsync(int trackNumber, int userCode, CancellationToken cancellationToken);
}

internal sealed class CalculationRequestPricingService : AbstractBaseConnection, ICalculationRequestPricingService
{
    public CalculationRequestPricingService(ISaleGetHandler saleGetHandler, IAfterSaleGetHandler afterSaleGetHandler, ITrackingQueryService trackingQueryService, IMoshtrakQueryService moshtrakQueryService, ICommonMemberQueryService commonMemberQueryService, IT15QueryService discountTypeQueryService, IMoshtrakService moshtrakService, IT51QueryService zoneQueryService, IConfiguration configuration, IMotherQueryService motherQueryService) : base(configuration)
    {
        _saleGetHandler = saleGetHandler;
        _saleGetHandler.NotNull(nameof(saleGetHandler));
        _afterSaleGetHandler = afterSaleGetHandler;
        _afterSaleGetHandler.NotNull(nameof(afterSaleGetHandler));
        _trackingQueryService = trackingQueryService;
        _trackingQueryService.NotNull(nameof(trackingQueryService));
        _moshtrakQueryService = moshtrakQueryService;
        _moshtrakQueryService.NotNull(nameof(moshtrakQueryService));
        _commonMemberQueryService = commonMemberQueryService;
        _commonMemberQueryService.NotNull(nameof(commonMemberQueryService));
        _discountTypeQueryService = discountTypeQueryService;
        _discountTypeQueryService.NotNull(nameof(discountTypeQueryService));
        _moshtrakService = moshtrakService;
        _moshtrakService.NotNull(nameof(moshtrakService));
        _zoneQueryService = zoneQueryService;
        _zoneQueryService.NotNull(nameof(zoneQueryService));
        _motherQueryService = motherQueryService;
        _motherQueryService.NotNull(nameof(motherQueryService));
    }

    private readonly ISaleGetHandler _saleGetHandler;
    private readonly IAfterSaleGetHandler _afterSaleGetHandler;
    private readonly ITrackingQueryService _trackingQueryService;
    private readonly IMoshtrakQueryService _moshtrakQueryService;
    private readonly ICommonMemberQueryService _commonMemberQueryService;
    private readonly IT15QueryService _discountTypeQueryService;
    private readonly IMoshtrakService _moshtrakService;
    private readonly IT51QueryService _zoneQueryService;
    private readonly IMotherQueryService _motherQueryService;
    private static readonly int _saleServiceId = ReportLiterals.SaleRequestTypeId;
    private static readonly int _afterSaleServiceId = ReportLiterals.AfterSaleRequestTypeId;
    private const int KartTypeId = 2;
    private const int InstallmentDueDays = 30;
    private static readonly string _insertBy = ReportLiterals.RayabPersian;
    private static readonly int _operator = ReportLiterals.RayabOperator;
    public async Task<ReportOutput<SaleAndAfterSaleHeaderOutputDto, SaleAndAfterSaleDataOutputDto>> CalculationRequestAsync(int trackNumber, int userCode, CancellationToken cancellationToken)
    {
        TrackingOutputDto trackingInfo = await _trackingQueryService.GetLatest(trackNumber);
        ValidatePricingStatus(trackingInfo.StatusId);
        MoshtrakOutputDto? moshtrakInfo = (await _moshtrakQueryService.Get(new MoshtrakGetDto(trackingInfo.ZoneId, null, null, trackNumber), MoshtrakSearchTypeEnum.ByTrackNumber)).FirstOrDefault();
        if (moshtrakInfo is null || moshtrakInfo.IsRegistered)
            throw new InvalidTrackingException(ExceptionLiterals.InvalidStatusId);
        await ValidateSewageStateAsync(moshtrakInfo, trackingInfo.ServiceGroupId);

        ReportOutput<SaleAndAfterSaleHeaderOutputDto, SaleAndAfterSaleDataOutputDto> result;
        if (trackingInfo.ServiceGroupId == _saleServiceId)
        {
            result = await CalculateSaleAsync(moshtrakInfo, cancellationToken);
        }
        else if (trackingInfo.ServiceGroupId == _afterSaleServiceId)
        {
            result = await CalculateAfterSaleAsync(moshtrakInfo, cancellationToken);
        }
        else
        {
            throw new InvalidTrackingException(ExceptionLiterals.InvalidCalculation);
        }

        await PersistCalculationAsync(result, moshtrakInfo, trackingInfo);
        return result;
    }

    internal static void ValidatePricingStatus(int statusId)
    {
        if ((TrackingStatusEnum)statusId is not (TrackingStatusEnum.SetAssessmentResult or TrackingStatusEnum.ReCalculation))
            throw new InvalidTrackingException(ExceptionLiterals.InvalidStatusId);
    }

    private async Task ValidateSewageStateAsync(MoshtrakOutputDto moshtrakInfo, int requestTypeId)
    {
        SewageStateEnum sewageState = await _zoneQueryService.GetSewageState(moshtrakInfo.ZoneId, true);
        if (requestTypeId == _saleServiceId && sewageState == SewageStateEnum.Must && !moshtrakInfo.HasEnsheabFazelab)
        {
            //throw new AfterSaleException(ExceptionLiterals.MustSelectSewageOffering);
        }
        if (sewageState == SewageStateEnum.None && moshtrakInfo.HasEnsheabFazelab)
        {
            throw new AfterSaleException(ExceptionLiterals.NoSelectSewageOffering);
        }
    }

    private async Task<ReportOutput<SaleAndAfterSaleHeaderOutputDto, SaleAndAfterSaleDataOutputDto>> CalculateSaleAsync(MoshtrakOutputDto moshtrakInfo, CancellationToken cancellationToken)
    {
        SaleInputDto saleInputDto = await CreateNewSaleInputAsync(moshtrakInfo, _motherQueryService);
        ReportOutput<SaleHeaderOutputDto, SaleDataOutputDto> saleResult = await _saleGetHandler.Handle(saleInputDto, cancellationToken);
        return await BuildCalculationReportAsync(saleResult.Title, saleResult.ReportData, moshtrakInfo.BrokerId);
    }

    internal static async Task<SaleInputDto> CreateNewSaleInputAsync(MoshtrakOutputDto moshtrakInfo, IMotherQueryService motherQueryService)
    {
        SaleInputDto input = CreateNewSaleInput(moshtrakInfo);
        string stringTrackNumber = string.IsNullOrWhiteSpace(moshtrakInfo.StringTrackNumber)
            ? moshtrakInfo.TrackNumber.ToString("D11")
            : moshtrakInfo.StringTrackNumber.Trim();
        input.InheritedShare = await motherQueryService.GetInheritedShareAsync(stringTrackNumber, moshtrakInfo.ZoneId);
        return input;
    }

    private static SaleInputDto CreateNewSaleInput(MoshtrakOutputDto moshtrakInfo)
    {
        ValidateNewSaleSewageData(moshtrakInfo);
        bool hasArticle11 = HasArticle11(moshtrakInfo);
        return new SaleInputDto()
        {
            WaterDiameterId = (short)moshtrakInfo.MeterDiameterId,
            SiphonDiameterId = (short)moshtrakInfo.MainSiphon,
            ZoneId = moshtrakInfo.ZoneId,
            UsageId = moshtrakInfo.UsageId,
            Block = moshtrakInfo.BlockId,
            HasWaterBroker = moshtrakInfo.HasBroker,
            ContractualCapacity = moshtrakInfo.ContractualCapacity,
            DomesticUnit = moshtrakInfo.DomesticUnit,
            CommertialUnit = moshtrakInfo.CommercialUnit,
            OtherUnit = moshtrakInfo.OtherUnit,
            SewageContractualCapacity = (moshtrakInfo.ContractualCapacity - moshtrakInfo.SewageContractualCapacity),
            SewageDomesticUnit = (moshtrakInfo.DomesticUnit - moshtrakInfo.SewageDomesticUnit),
            SewageCommertialUnit = (moshtrakInfo.CommercialUnit - moshtrakInfo.SewageCommercialUnit),
            SewageOtherUnit = (moshtrakInfo.OtherUnit - moshtrakInfo.SewageOtherUnit),
            DiscountCount = moshtrakInfo.DiscountCount,
            DiscountTypeId = moshtrakInfo.DiscountTypeId,
            // s34/s35 mean exclusion from discount, not eligibility for discount.
            IsSewageDiscount = !moshtrakInfo.HasAdamTakhfifFazelab,
            IsWaterDiscount = !moshtrakInfo.HasAdamTakhfifAb,
            HasWaterArticle11 = hasArticle11,
            HasSewageArticle11 = moshtrakInfo.MainSiphon > 0 ? hasArticle11 : false,
        };
    }
    private static bool HasArticle11(MoshtrakOutputDto moshtrakInfo)
    {
        bool isVillage = moshtrakInfo.ZoneId > 140000;
        if (isVillage)
        {
            return TariffRuleChecker.RuralButIsMetro(moshtrakInfo.ZoneId, moshtrakInfo.ReadingNumber);
        }
        else
        {
            return !TariffRuleChecker.IsDolatabadOrHabibabadWithConditionEshtrak(moshtrakInfo.ZoneId, moshtrakInfo.ReadingNumber);
        }
    }

    private static void ValidateNewSaleSewageData(MoshtrakOutputDto request)
    {
        if (request.MainSiphon <= 0)
        {
            return;
        }

        if (request.SewageDomesticUnit < 0 || request.SewageCommercialUnit < 0 ||
            request.SewageOtherUnit < 0 || request.SewageContractualCapacity < 0)
        {
            throw new SaleException(ExceptionLiterals.InvalidSewageCalculationData);
        }

        // Article 11 does not apply to villages. Its usage rules differ from subscription fees.
        bool hasArticle11 = request.ZoneId <= 140000;
        bool domestic = SaleRuleChecker.IsDomestic(request.UsageId);
        bool mixed = SaleRuleChecker.IsDomesticCommercial(request.UsageId);
        bool domesticArticle11 = SaleRuleChecker.IsDomesticOrResidence(request.UsageId);
        if ((domestic || (hasArticle11 && domesticArticle11)) && request.SewageDomesticUnit == 0)
        {
            //throw new SaleException(ExceptionLiterals.InvalidSewageDomesticUnit);
        }
        if (hasArticle11 && (mixed || !domesticArticle11) && request.SewageContractualCapacity == 0)
        {
            //throw new SaleException(ExceptionLiterals.InvalidSewageContractualCapacity);
        }

        // Non-domestic subscription uses capacity and commercial units; commercial usage also uses domestic units.
        bool hasSubscriptionBase = domestic
            ? request.SewageDomesticUnit > 0
            : request.SewageContractualCapacity > 0 || request.SewageCommercialUnit > 0 ||
                (SaleRuleChecker.IsCommercial(request.UsageId) && request.SewageDomesticUnit > 0);
        if (!hasSubscriptionBase)
        {
            //throw new SaleException(ExceptionLiterals.InvalidSewageCalculationData);
        }
    }

    private async Task<ReportOutput<SaleAndAfterSaleHeaderOutputDto, SaleAndAfterSaleDataOutputDto>> CalculateAfterSaleAsync(MoshtrakOutputDto moshtrakInfo, CancellationToken cancellationToken)
    {
        MoshtrakServiceDto moshtrakServiceSelected = _moshtrakService.GetMoshtrakServiceDto(moshtrakInfo);
        MemberInfoGetDto? previousMoshtrakInfo = await _commonMemberQueryService.Get(new ZoneIdAndCustomerNumber(moshtrakInfo.ZoneId, moshtrakInfo.CustomerNumber));
        if (previousMoshtrakInfo is null)
            throw new InvalidTrackingException(ExceptionLiterals.InvalidTrackNumber);
        MoshtrakOutputDto? previousRequest = await _moshtrakQueryService.GetPreviousFinalizedCalculationAsync(moshtrakInfo.ZoneId, moshtrakInfo.CustomerNumber, moshtrakInfo.TrackNumber);
        ICollection<int> selectedServices = await _moshtrakService.GetServicesSelected(moshtrakServiceSelected, _afterSaleServiceId);
        bool priceSewage = AfterSaleServiceRules.RequiresSewagePricing(selectedServices);
        bool hasArticle11 = HasArticle11(moshtrakInfo);
        AfterSaleItemsInputDto previousInfo = CreatePreviousSaleInput(previousMoshtrakInfo, previousRequest, moshtrakInfo.HasBroker, priceSewage);
        AfterSaleItemsInputDto currentInfo = new()
        {
            WaterDiameterId = (short)moshtrakInfo.MeterDiameterId,
            SiphonDiameterId = moshtrakInfo.MainSiphon > 0 ? (short)moshtrakInfo.MainSiphon : null,
            UsageId = moshtrakInfo.UsageId,
            HasWaterBroker = moshtrakInfo.HasBroker,
            ContractualCapacity = moshtrakInfo.ContractualCapacity,
            DomesticUnit = moshtrakInfo.DomesticUnit,
            CommertialUnit = moshtrakInfo.CommercialUnit,
            OtherUnit = moshtrakInfo.OtherUnit,
            SewageContractualCapacity = (moshtrakInfo.ContractualCapacity - moshtrakInfo.SewageContractualCapacity),
            SewageDomesticUnit = (moshtrakInfo.DomesticUnit - moshtrakInfo.SewageDomesticUnit),
            SewageCommertialUnit = (moshtrakInfo.CommercialUnit - moshtrakInfo.SewageCommercialUnit),
            SewageOtherUnit = (moshtrakInfo.OtherUnit - moshtrakInfo.SewageOtherUnit),
            IsSewageDiscount = !moshtrakInfo.HasAdamTakhfifFazelab,
            IsWaterDiscount = !moshtrakInfo.HasAdamTakhfifAb,
            DiscountCount = moshtrakInfo.DiscountCount,
            DiscountTypeId = moshtrakInfo.DiscountTypeId,
        };
        if (priceSewage)
        {
            ValidateAfterSaleSewageData(previousInfo);
            ValidateAfterSaleSewageData(currentInfo);
        }
        AfterSaleInputDto afterSaleInputDto = new()
        {
            ZoneId = moshtrakInfo.ZoneId,
            Block = moshtrakInfo.BlockId,
            HasWaterArticle11 = hasArticle11,
            HasSewageArticle11 = moshtrakInfo.MainSiphon > 0 ? hasArticle11 : false,
            CompanyServiceIds = selectedServices,
            PreviousData = previousInfo,
            CurrentData = currentInfo,
        };
        FlatReportOutput<SaleHeaderOutputDto, AfterSaleDataOutputDto> afterSaleResult = await _afterSaleGetHandler.Handle(afterSaleInputDto, cancellationToken);
        return await BuildCalculationReportAsync(afterSaleResult.Title, afterSaleResult.ReportData.DifferentValue, moshtrakInfo.BrokerId);
    }

    private static AfterSaleItemsInputDto CreatePreviousSaleInput(MemberInfoGetDto member, MoshtrakOutputDto? previousRequest, bool hasBroker, bool priceSewage)
    {
        short siphon = 0;
        if (!string.IsNullOrWhiteSpace(member.MainSiphon) && !short.TryParse(member.MainSiphon, out siphon) && priceSewage)
            throw new SaleException(ExceptionLiterals.InvalidSewageCalculationData);
        bool hasSewage = siphon > 0;
        bool hasHistoricalSewage = hasSewage && previousRequest is { MainSiphon: > 0 };
        AfterSaleItemsInputDto previous = new AfterSaleItemsInputDto
        {
            WaterDiameterId = (short)member.MeterDiameterId,
            SiphonDiameterId = hasSewage ? siphon : null,
            UsageId = member.UsageId,
            HasWaterBroker = hasBroker,
            ContractualCapacity = member.ContractualCapacity,
            DomesticUnit = member.DomesticUnit,
            CommertialUnit = member.CommercialUnit,
            OtherUnit = member.OtherUnit,
            SewageContractualCapacity = hasHistoricalSewage ? (previousRequest.ContractualCapacity - previousRequest!.SewageContractualCapacity) : 0,
            SewageDomesticUnit = hasHistoricalSewage ? (previousRequest.DomesticUnit - previousRequest!.SewageDomesticUnit) : 0,
            SewageCommertialUnit = hasHistoricalSewage ? (previousRequest.ContractualCapacity - previousRequest!.SewageCommercialUnit) : 0,
            SewageOtherUnit = hasHistoricalSewage ? (previousRequest.OtherUnit - previousRequest!.SewageOtherUnit) : 0,
            IsSewageDiscount = previousRequest is not null && !previousRequest.HasAdamTakhfifFazelab,
            IsWaterDiscount = previousRequest is not null && !previousRequest.HasAdamTakhfifAb,
            DiscountCount = previousRequest?.DiscountCount ?? 0,
            DiscountTypeId = previousRequest?.DiscountTypeId ?? 0
        };
        // Legacy members have a siphon but no independent historical sewage dimensions.
        // Only the previous snapshot may fall back to the member's water dimensions.
        if (priceSewage && hasSewage && (!hasHistoricalSewage ||
            (previous.SewageDomesticUnit == 0 && previous.SewageCommertialUnit == 0 &&
             previous.SewageOtherUnit == 0 && previous.SewageContractualCapacity == 0)))
        {
            previous.SewageDomesticUnit = 0;// member.DomesticUnit;
            previous.SewageCommertialUnit = 0; //member.CommercialUnit;
            previous.SewageOtherUnit = 0; //member.OtherUnit;
            previous.SewageContractualCapacity = 0; //member.ContractualCapacity;
        }
        return previous;
    }

    private static void ValidateAfterSaleSewageData(AfterSaleItemsInputDto input)
    {
        if (input.SiphonDiameterId is null or <= 0)
            return;
        if (input.SewageDomesticUnit < 0 || input.SewageCommertialUnit < 0 ||
            input.SewageOtherUnit < 0 || input.SewageContractualCapacity < 0)
            throw new SaleException(ExceptionLiterals.InvalidSewageCalculationData);

        // Only subscription applies here, so do not impose new-sale Article 11 rules.
        bool hasSubscriptionBase = SaleRuleChecker.IsDomestic(input.UsageId)
            ? input.SewageDomesticUnit > 0
            : input.SewageContractualCapacity > 0 || input.SewageCommertialUnit > 0 ||
                (SaleRuleChecker.IsCommercial(input.UsageId) && input.SewageDomesticUnit > 0);
        if (!hasSubscriptionBase)
            throw new SaleException(ExceptionLiterals.InvalidSewageCalculationData);
    }

    private async Task<ReportOutput<SaleAndAfterSaleHeaderOutputDto, SaleAndAfterSaleDataOutputDto>> BuildCalculationReportAsync(string title, IEnumerable<SaleDataOutputDto> items, int brokerId)
    {
        IEnumerable<NumericDictionary> discountTypes = await _discountTypeQueryService.Get();
        List<SaleAndAfterSaleDataOutputDto> data = items
            .Where(item => brokerId == 0 || item.Id != (int)OfferingEnum.WaterEquipment)
            .Select(item => new SaleAndAfterSaleDataOutputDto(
            item.Id,
            item.Title,
            item.Amount,
            item.Discount,
            item.FinalAmount,
            item.DiscountTypeId,
            discountTypes?.FirstOrDefault(discount => discount.Id == item.DiscountTypeId)?.Title ?? string.Empty,
            false)).ToList();

        // Keep the original amount and discount totals, but retain items with a nonzero payable
        // even when their original amount is zero (for example, a change in discount alone).
        SaleAndAfterSaleHeaderOutputDto header = CalculateHeader(data);
        return new(title, header, data.Where(item => item.Amount != 0 || item.FinalAmount != 0).ToList());
    }

    private SaleAndAfterSaleHeaderOutputDto CalculateHeader(IEnumerable<SaleAndAfterSaleDataOutputDto> data)
    {
        long amount = data?.Sum(s => s.Amount) ?? 0;
        long discount = data?.Sum(s => s.Discount) ?? 0;
        // After-sale refund rules can change FinalAmount independently of Amount and Discount.
        long finalAmount = data?.Sum(s => s.FinalAmount) ?? 0;
        return new SaleAndAfterSaleHeaderOutputDto(amount, discount, finalAmount, data?.Count() ?? 0);
    }

    private async Task PersistCalculationAsync(ReportOutput<SaleAndAfterSaleHeaderOutputDto, SaleAndAfterSaleDataOutputDto> input, MoshtrakOutputDto moshtrakInfo, TrackingOutputDto trackingInfo)
    {
        input.ReportHeader.ItemCount = input.ReportData.Count();
        ICollection<KartInsertDto> kartsInsertDto = CreateKartRows(input.ReportHeader, input.ReportData, moshtrakInfo);
        GhestInsertDto ghestInsertDto = CreateGhestRow(input.ReportHeader, moshtrakInfo, trackingInfo.BillId);
        string dbName = GetDbName(moshtrakInfo.ZoneId);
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
                await kartCommandService.RemoveRequestRowsAsync(trackingInfo.StringTrackNumber, trackingInfo.ZoneId, dbName);
                await ghestCommandService.RemoveRequestRowsAsync(trackingInfo.StringTrackNumber, trackingInfo.ZoneId, dbName);
                await kartCommandService.Insert(kartsInsertDto, false, dbName);
                await ghestCommandService.Insert(ghestInsertDto, dbName);
                transaction.Commit();
            }
        }
    }

    private ICollection<KartInsertDto> CreateKartRows(SaleAndAfterSaleHeaderOutputDto header, IEnumerable<SaleAndAfterSaleDataOutputDto> items, MoshtrakOutputDto moshtrakInfo)
    {
        return items.Select(s => new KartInsertDto()
        {
            ZoneId = moshtrakInfo.ZoneId,
            CustomerNumber = moshtrakInfo.CustomerNumber,
            ReadingNumber = moshtrakInfo.ReadingNumber,
            StringTrackNumber = moshtrakInfo.TrackNumber.ToString().PadLeft(11, '0'),
            Serial = 0,
            Barge = 0,
            CurrentDateJalali = DateTime.Now.ToShortPersianDateString(),
            DueDateJalali = DateTime.Now.AddMonths(1).ToShortPersianDateString(),
            DiscountTypeId = s.DiscountTypeId,
            FinalAmount = s.FinalAmount,
            Amount = s.Amount,
            DiscountAmount = s.Discount ?? 0,
            PardN = 0,
            PardG = 0,
            Sum = s.FinalAmount,
            AmountItemId = s.Id, //todo: check has same id
            SiphonId = moshtrakInfo.MainSiphon,
            UsageId = moshtrakInfo.UsageId,
            IsRegister = false,
            TotalServicesAmount = header.FinalAmount,
            FirstInstallment = s.FinalAmount,
            JGEST_FA = 0,
            PishFa = 0,
            InstallmentPercent = 100,
            Operator = _operator,
            DomesticUnit = moshtrakInfo.DomesticUnit,
            CommercialUnit = moshtrakInfo.CommercialUnit,
            OtherUnit = moshtrakInfo.OtherUnit,
            KartTypeId = KartTypeId, //todo,
            InsertedBy = _insertBy,
            BankDateJalali = string.Empty,
            Installment = 0, //todo
            InstallmentCount = 1,
            MeterDiameterId = moshtrakInfo.MeterDiameterId,
            Ser = 0,
            Type = 1, //todo
        }).ToList();
    }

    private GhestInsertDto CreateGhestRow(SaleAndAfterSaleHeaderOutputDto header, MoshtrakOutputDto m, string billId)
    {
        if (string.IsNullOrWhiteSpace(billId))
        {
            throw new InvalidBillIdException(ExceptionLiterals.InvalidBillId);
        }

        return new GhestInsertDto()
        {
            ZoneId = m.ZoneId,
            CustomerNumber = m.CustomerNumber,
            StringTrackNumber = m.TrackNumber.ToString().PadLeft(11, '0'),
            Identify = 0, //todo
            Cod1 = 0,
            Cod2 = 0,
            Cod3 = 0,
            Barge = 0, //todo
            Payable = header.FinalAmount,
            Type = 0, //todo
            InstallmentNumber = 0,
            CurrentDateJalali = DateTime.Now.ToShortPersianDateString(),
            DueDateJalali = DateTime.Now.AddDays(InstallmentDueDays).ToShortPersianDateString(),
            InsertBy = _insertBy,
            BillId = billId ?? string.Empty, //todo:remove
            PaymentId = header.FinalAmount < 0 ? string.Empty : TransactionIdGenerator.GeneratePaymentId(header.FinalAmount, billId, $"{CommonLiterals.BranchPayIdUniqueCode}00")
        };
    }
}
