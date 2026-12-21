using Aban360.CalculationPool.Application.Features.Sale.Handlers.Queries.Contracts;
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
    public CalculationRequestPricingService(ISaleGetHandler saleGetHandler, IAfterSaleGetHandler afterSaleGetHandler, ITrackingQueryService trackingQueryService, IMoshtrakQueryService moshtrakQueryService, ICommonMemberQueryService commonMemberQueryService, IT15QueryService discountTypeQueryService, IMoshtrakService moshtrakService, IT51QueryService zoneQueryService, IConfiguration configuration) : base(configuration)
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
    }

    private readonly ISaleGetHandler _saleGetHandler;
    private readonly IAfterSaleGetHandler _afterSaleGetHandler;
    private readonly ITrackingQueryService _trackingQueryService;
    private readonly IMoshtrakQueryService _moshtrakQueryService;
    private readonly ICommonMemberQueryService _commonMemberQueryService;
    private readonly IT15QueryService _discountTypeQueryService;
    private readonly IMoshtrakService _moshtrakService;
    private readonly IT51QueryService _zoneQueryService;
    private static int _saleServiceId = ReportLiterals.SaleRequestTypeId;
    private static int _afterSaleServiceId = ReportLiterals.AfterSaleRequestTypeId;
    private static int _kartTypeId = 2;
    private static int _intervalDueDate = 30;
    private static string _insertBy = ReportLiterals.RayabPersian;
    private static int _operator = ReportLiterals.RayabOperator;
    public async Task<ReportOutput<SaleAndAfterSaleHeaderOutputDto, SaleAndAfterSaleDataOutputDto>> CalculationRequestAsync(int trackNumber, int userCode, CancellationToken cancellationToken)
    {
        TrackingOutputDto trackingInfo = await _trackingQueryService.GetLatest(trackNumber);
        if (trackingInfo.StatusId != (int)TrackingStatusEnum.SetAssessmentResult)
        {
            //throw new InvalidTrackingException(ExceptionLiterals.InvalidStatusId);
        }
        MoshtrakOutputDto moshtrakInfo = (await _moshtrakQueryService.Get(new MoshtrakGetDto(trackingInfo.ZoneId, null, null, trackNumber), MoshtrakSearchTypeEnum.ByTrackNumber)).FirstOrDefault();
        await SewageStateValdiate(moshtrakInfo, trackingInfo.ServiceGroupId);

        if (trackingInfo.ServiceGroupId == _saleServiceId)
        {
            ReportOutput<SaleAndAfterSaleHeaderOutputDto, SaleAndAfterSaleDataOutputDto> result = await CalculationRequestGetSaleResult(moshtrakInfo, cancellationToken);
            await CalculationRequestExecSql(result, moshtrakInfo, userCode, trackingInfo.BillId);
            return result;
        }
        else if (trackingInfo.ServiceGroupId == _afterSaleServiceId)
        {
            ReportOutput<SaleAndAfterSaleHeaderOutputDto, SaleAndAfterSaleDataOutputDto> result = await CalculationRequestGetAfterSaleResult(moshtrakInfo, cancellationToken);
            await CalculationRequestExecSql(result, moshtrakInfo, userCode, trackingInfo.BillId);
            return result;
        }

        throw new InvalidTrackingException(ExceptionLiterals.InvalidCalculation);
    }

    private async Task SewageStateValdiate(MoshtrakOutputDto moshtrakInfo, int requestTypeId)
    {
        SewageStateEnum sewageState = await _zoneQueryService.GetSewageState(moshtrakInfo.ZoneId, true);
        if (requestTypeId == _saleServiceId)
        {
            if (sewageState == SewageStateEnum.Must && !moshtrakInfo.HasEnsheabFazelab)
            {
                throw new AfterSaleException(ExceptionLiterals.MustSelectSewageOffering);
            }
        }
        if (sewageState == SewageStateEnum.None && moshtrakInfo.HasEnsheabFazelab)
        {
            throw new AfterSaleException(ExceptionLiterals.NoSelectSewageOffering);
        }
    }

    private async Task<ReportOutput<SaleAndAfterSaleHeaderOutputDto, SaleAndAfterSaleDataOutputDto>> CalculationRequestGetSaleResult(MoshtrakOutputDto moshtrakInfo, CancellationToken cancellationToken)
    {
        SaleInputDto saleInputDto = new()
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
            SewageContractualCapacity = moshtrakInfo.SewageContractualCapacity,
            SewageDomesticUnit = moshtrakInfo.SewageDomesticUnit,
            SewageCommertialUnit = moshtrakInfo.SewageCommercialUnit,
            SewageOtherUnit = moshtrakInfo.SewageOtherUnit,
            DiscountCount = moshtrakInfo.DiscountCount,
            DiscountTypeId = moshtrakInfo.DiscountTypeId,
            IsSewageDiscount = moshtrakInfo.HasAdamTakhfifFazelab,
            IsWaterDiscount = moshtrakInfo.HasAdamTakhfifAb,
            HasWaterArticle11 = true,
            HasSewageArticle11 = moshtrakInfo.MainSiphon > 0,
        };
        ReportOutput<SaleHeaderOutputDto, SaleDataOutputDto> saleResult = await _saleGetHandler.Handle(saleInputDto, cancellationToken);
        IEnumerable<SaleAndAfterSaleDataOutputDto> data = await CalculationRequestGetSaleResult(saleResult.ReportData);
        ReportOutput<SaleAndAfterSaleHeaderOutputDto, SaleAndAfterSaleDataOutputDto> result = new(saleResult.Title, CalculationRequestGetHeaderResul(data), data.Where(o => o.Amount != 0).ToList());
        return result;
    }

    private async Task<ReportOutput<SaleAndAfterSaleHeaderOutputDto, SaleAndAfterSaleDataOutputDto>> CalculationRequestGetAfterSaleResult(MoshtrakOutputDto moshtrakInfo, CancellationToken cancellationToken)
    {
        MoshtrakServiceDto moshtrakServiceSelected = CalculationRequestGetMoshtrakService(moshtrakInfo);
        MemberInfoGetDto previousMoshtrakInfo = await _commonMemberQueryService.Get(new ZoneIdAndCustomerNumber(moshtrakInfo.ZoneId, moshtrakInfo.CustomerNumber));
        AfterSaleItemsInputDto previousInfo = new()
        {
            WaterDiameterId = (short)previousMoshtrakInfo.MeterDiameterId,
            SiphonDiameterId = short.Parse(previousMoshtrakInfo.MainSiphon),
            UsageId = previousMoshtrakInfo.UsageId,
            HasWaterBroker = moshtrakInfo.HasBroker,
            ContractualCapacity = previousMoshtrakInfo.ContractualCapacity,
            DomesticUnit = previousMoshtrakInfo.DomesticUnit,
            CommertialUnit = previousMoshtrakInfo.CommercialUnit,
            OtherUnit = previousMoshtrakInfo.OtherUnit,
            SewageContractualCapacity = 0,
            SewageDomesticUnit = 0,
            SewageCommertialUnit = 0,
            SewageOtherUnit = 0,
            IsSewageDiscount = moshtrakInfo.HasAdamTakhfifFazelab,
            IsWaterDiscount = moshtrakInfo.HasAdamTakhfifAb,
            DiscountCount = 0, //todo,
            DiscountTypeId = 0, //todo,
        };
        AfterSaleItemsInputDto currentInfo = new()
        {
            WaterDiameterId = (short)moshtrakInfo.MeterDiameterId,
            SiphonDiameterId = (short)moshtrakInfo.MainSiphon,
            UsageId = moshtrakInfo.UsageId,
            HasWaterBroker = moshtrakInfo.HasBroker,
            ContractualCapacity = moshtrakInfo.ContractualCapacity,
            DomesticUnit = moshtrakInfo.DomesticUnit,
            CommertialUnit = moshtrakInfo.CommercialUnit,
            OtherUnit = moshtrakInfo.OtherUnit,
            SewageContractualCapacity = moshtrakInfo.SewageContractualCapacity,
            SewageDomesticUnit = moshtrakInfo.SewageDomesticUnit,
            SewageCommertialUnit = moshtrakInfo.SewageCommercialUnit,
            SewageOtherUnit = moshtrakInfo.SewageOtherUnit,
            IsSewageDiscount = moshtrakInfo.HasAdamTakhfifFazelab,
            IsWaterDiscount = moshtrakInfo.HasAdamTakhfifAb,
            DiscountCount = moshtrakInfo.DiscountCount,
            DiscountTypeId = moshtrakInfo.DiscountTypeId,
        };
        AfterSaleInputDto afterSaleInputDto = new()
        {
            ZoneId = moshtrakInfo.ZoneId,
            Block = moshtrakInfo.BlockId,
            HasWaterArticle11 = false, //todo
            HasSewageArticle11 = false, //todo
            CompanyServiceIds = await _moshtrakService.GetServicesSelected(moshtrakServiceSelected, _afterSaleServiceId),
            PreviousData = previousInfo,
            CurrentData = currentInfo,
        };
        FlatReportOutput<SaleHeaderOutputDto, AfterSaleDataOutputDto> afterSaleResult = await _afterSaleGetHandler.Handle(afterSaleInputDto, cancellationToken);
        IEnumerable<SaleAndAfterSaleDataOutputDto> data = await CalculationRequestGetAfterSaleResult(afterSaleResult.ReportData);
        ReportOutput<SaleAndAfterSaleHeaderOutputDto, SaleAndAfterSaleDataOutputDto> result = new(afterSaleResult.Title, CalculationRequestGetHeaderResul(data), data.Where(o => o.Amount != 0).ToList());
        return result;
    }

    private MoshtrakServiceDto CalculationRequestGetMoshtrakService(MoshtrakOutputDto serviceSelected)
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

    private async Task<IEnumerable<SaleAndAfterSaleDataOutputDto>> CalculationRequestGetSaleResult(IEnumerable<SaleDataOutputDto> data)
    {
        IEnumerable<NumericDictionary> discountTypes = await _discountTypeQueryService.Get();
        return data.Select(s => new SaleAndAfterSaleDataOutputDto(s.Id, s.Title, s.Amount, s.Discount, s.FinalAmount, s.DiscountTypeId, discountTypes?.Where(d => d.Id == s.DiscountTypeId)?.FirstOrDefault()?.Title ?? string.Empty, false));
    }

    private async Task<IEnumerable<SaleAndAfterSaleDataOutputDto>> CalculationRequestGetAfterSaleResult(AfterSaleDataOutputDto data)
    {
        IEnumerable<NumericDictionary> discountTypes = await _discountTypeQueryService.Get();
        return data.DifferentValue.Select(s => new SaleAndAfterSaleDataOutputDto(s.Id, s.Title, s.Amount, s.Discount, s.FinalAmount, s.DiscountTypeId, discountTypes?.Where(d => d.Id == s.DiscountTypeId)?.FirstOrDefault()?.Title ?? string.Empty, false));
    }

    private SaleAndAfterSaleHeaderOutputDto CalculationRequestGetHeaderResul(IEnumerable<SaleAndAfterSaleDataOutputDto> data)
    {
        long amount = data?.Sum(s => s.Amount) ?? 0;
        long discount = data?.Sum(s => s.Discount) ?? 0;
        return new SaleAndAfterSaleHeaderOutputDto(amount, discount, amount - discount, data?.Count() ?? 0);
    }

    private async Task CalculationRequestExecSql(ReportOutput<SaleAndAfterSaleHeaderOutputDto, SaleAndAfterSaleDataOutputDto> input, MoshtrakOutputDto moshtrakInfo, int userCode, string billId)
    {
        //IEnumerable<SaleAndAfterSaleDataOutputDto> validOfferings = input.ReportData.Where(o => o.Amount != 0).ToList();
        input.ReportHeader.ItemCount = input.ReportData.Where(o => o.Amount != 0).Count();
        ICollection<KartInsertDto> kartsInsertDto = CalculationRequestGetKartsInsertDto(input.ReportHeader, input.ReportData, moshtrakInfo, userCode);
        GhestInsertDto ghestInsertDto = CalculationRequestGetGhestInsertDto(input.ReportHeader, input.ReportData, moshtrakInfo, billId);
        string dbName = GetDbName(moshtrakInfo.ZoneId);
        using (IDbConnection connection = _sqlReportConnection)
        {
            if (connection.State != ConnectionState.Open)
            {
                connection.Open();
            }

            using (IDbTransaction transaction = connection.BeginTransaction(IsolationLevel.ReadUncommitted))
            {
                TrackingCommandService trackingCommandService = new(connection, transaction);
                KartCommandService kartCommandService = new(connection, transaction);
                GhestCommandService ghestCommandService = new(connection, transaction);
                await kartCommandService.Remove(moshtrakInfo.StringTrackNumber, dbName);
                await ghestCommandService.Remove(moshtrakInfo.StringTrackNumber, dbName);
                await kartCommandService.Insert(kartsInsertDto, false, dbName);
                await ghestCommandService.Insert(ghestInsertDto, dbName);
                transaction.Commit();
            }
        }
    }

    private ICollection<KartInsertDto> CalculationRequestGetKartsInsertDto(SaleAndAfterSaleHeaderOutputDto header, IEnumerable<SaleAndAfterSaleDataOutputDto> datas, MoshtrakOutputDto moshtrakInfo, int userCode)
    {
        int[] disallowedInsertCategory =
        {
            (int)OfferingEnum.WaterEquipment
        };
        return datas.Where(s => moshtrakInfo.BrokerId == 0 || !disallowedInsertCategory.Contains(s.Id)).Select(s => new KartInsertDto()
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
            KartTypeId = _kartTypeId, //todo,
            InsertedBy = _insertBy,
            BankDateJalali = string.Empty,
            Installment = 0, //todo
            InstallmentCount = 1,
            MeterDiameterId = moshtrakInfo.MeterDiameterId,
            Ser = 0,
            Type = 1, //todo
        }).ToList();
    }

    private GhestInsertDto CalculationRequestGetGhestInsertDto(SaleAndAfterSaleHeaderOutputDto header, IEnumerable<SaleAndAfterSaleDataOutputDto> datas, MoshtrakOutputDto m, string billId)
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
            DueDateJalali = DateTime.Now.AddDays(_intervalDueDate).ToShortPersianDateString(),
            InsertBy = _insertBy,
            BillId = billId ?? string.Empty, //todo:remove
            PaymentId = header.FinalAmount < 0 ? string.Empty : TransactionIdGenerator.GeneratePaymentId(header.FinalAmount, billId, $"{CommonLiterals.BranchPayIdUniqueCode}00")
        };
    }
}
