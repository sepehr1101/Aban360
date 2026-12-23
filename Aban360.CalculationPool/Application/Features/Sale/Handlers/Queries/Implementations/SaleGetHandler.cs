using Aban360.CalculationPool.Application.Features.Sale.Handlers.Queries.Contracts;
using Aban360.CalculationPool.Application.Features.Sale.Helpers;
using Aban360.CalculationPool.Domain.Constants;
using Aban360.CalculationPool.Domain.Features.Sale.Dto.Input;
using Aban360.CalculationPool.Domain.Features.Sale.Dto.Output;
using Aban360.CalculationPool.Persistence.Features.Sale.Queries.Contracts;
using Aban360.ClaimPool.Domain.Constants;
using Aban360.ClaimPool.Persistence.Features.Land.Queries.Contracts;
using Aban360.Common.BaseEntities;
using Aban360.Common.Exceptions;
using Aban360.Common.Extensions;
using Aban360.Common.Literals;
using Aban360.LocationPool.Persistence.Features.MainHierarchy.Queries.Contracts;
using Aban360.OldCalcPool.Domain.Features.Rules.Dto.Queries;
using Aban360.OldCalcPool.Persistence.Features.Rules.Queries.Contracts;
using Aban360.ReportPool.GatewayAdhoc.Features.ConsumersInfo.Contracts;
using DNTPersianUtils.Core;
using FluentValidation;
using FluentValidation.Results;

namespace Aban360.CalculationPool.Application.Features.Sale.Handlers.Queries.Implementations
{
    internal sealed class SaleGetHandler : ISaleGetHandler
    {
        private readonly IInstallationAndEquipmentQueryService _installationAndEquipmentService;
        private readonly IArticle11QueryService _article11QueryService;
        private readonly IEquipmentBrokerAndZoneQueryService _equipmentBrokerAndZoneQueryService;
        private readonly IOfferingQueryService _offeringQueryService;
        private readonly IAdjustmentFactorQueryService _adjustmentFactorQueryService;
        private readonly IZoneAddHoc _zoneAddHoc;
        private readonly IT51QueryService _zoneQueryService;
        private readonly IValidator<SaleInputDto> _validator;
        private const string ReportTitle = "فروش انشعاب";
        private const string Article2Title = "تبصره 2";
        private const int NonDomesticAdjustmentFactor = 285000;
        private const int NonDomesticFixedAmount = 1140000;
        private const float DomesticSewageMultiplier = 0.7f;
        private const float NonDomesticSewageMultiplier = 1f;

        public SaleGetHandler(
            IInstallationAndEquipmentQueryService installationAndEquipmentService,
            IArticle11QueryService article11QueryService,
            IEquipmentBrokerAndZoneQueryService equipmentBrokerAndZoneQueryService,
            IOfferingQueryService offeringQueryService,
            IAdjustmentFactorQueryService adjustmentFactorQueryService,
            IZoneAddHoc zoneAddHoc,
            IT51QueryService zoneQueryService,
            IValidator<SaleInputDto> validator)
        {
            _installationAndEquipmentService = installationAndEquipmentService;
            _installationAndEquipmentService.NotNull(nameof(installationAndEquipmentService));

            _article11QueryService = article11QueryService;
            _article11QueryService.NotNull(nameof(article11QueryService));

            _equipmentBrokerAndZoneQueryService = equipmentBrokerAndZoneQueryService;
            _equipmentBrokerAndZoneQueryService.NotNull(nameof(equipmentBrokerAndZoneQueryService));

            _offeringQueryService = offeringQueryService;
            _offeringQueryService.NotNull(nameof(offeringQueryService));

            _adjustmentFactorQueryService = adjustmentFactorQueryService;
            _adjustmentFactorQueryService.NotNull(nameof(adjustmentFactorQueryService));

            _zoneAddHoc = zoneAddHoc;
            _zoneAddHoc.NotNull(nameof(zoneAddHoc));

            _zoneQueryService = zoneQueryService;
            _zoneQueryService.NotNull(nameof(zoneQueryService));

            _validator = validator;
            _validator.NotNull(nameof(validator));
        }

        public async Task<ReportOutput<SaleHeaderOutputDto, SaleDataOutputDto>> Handle(SaleInputDto inputDto, CancellationToken cancellationToken)
        {
            await Validate(inputDto, cancellationToken);
            // Validate the full assessed request first; a fully inherited share can legitimately leave zero chargeable units.
            inputDto = SaleInheritedShareCalculator.GetChargeableInput(inputDto);
            bool hasBroker = inputDto.HasWaterBroker ?? (await _equipmentBrokerAndZoneQueryService.Get(inputDto.ZoneId)) is { Id: > 0 };

            // Calculate all charges before applying discounts. The order also determines the report rows.
            List<SaleDataOutputDto> data =
            [
                .. await CalculateInstallationAndEquipment(inputDto),
                .. await CalculateArticle11(inputDto),
                .. await CalculateSubscription(inputDto),
            ];
            ApplyDiscounts(inputDto, data);

            SaleHeaderOutputDto header = CalculateHeader(data, hasBroker);
            ReportOutput<SaleHeaderOutputDto, SaleDataOutputDto> result = new(ReportTitle, header, data);

            return result;
        }

        public async Task<ReportOutput<SaleHeaderReportOutputDto, SaleDataOutputDto>> ReportHandle(SaleInputDto inputDto, CancellationToken cancellationToken)
        {
            ReportOutput<SaleHeaderOutputDto, SaleDataOutputDto> data = await Handle(inputDto, cancellationToken);
            SaleHeaderReportOutputDto reportHeader = new SaleHeaderReportOutputDto()
            {
                HasBroker = data.ReportHeader.HasBroker,
                BrokerAmount = data.ReportHeader.BrokerAmount,
                BrokerItemCount = data.ReportHeader.BrokerItemCount,
                CompanyAmount = data.ReportHeader.CompanyAmount,
                CompanyDiscountAmount = data.ReportHeader.CompanyDiscountAmount,
                CompanyFinalAmount = data.ReportHeader.CompanyFinalAmount,
                CompanyItemCount = data.ReportHeader.CompanyItemCount,
                SumAmount = data.ReportHeader.SumAmount,
                PayableAmount = data.ReportHeader.PayableAmount,
                ItemCount = data.ReportHeader.ItemCount
            };

            return new ReportOutput<SaleHeaderReportOutputDto, SaleDataOutputDto>(data.Title, reportHeader, data.ReportData);
        }

        private SaleHeaderOutputDto CalculateHeader(IEnumerable<SaleDataOutputDto> salesData, bool hasBroker)
        {
            // Only water equipment is charged by the broker.
            IEnumerable<SaleDataOutputDto> brokerItems = hasBroker
                ? salesData.Where(item => item.Id == (short)OfferingEnum.WaterEquipment)
                : Array.Empty<SaleDataOutputDto>();
            IEnumerable<SaleDataOutputDto> companyItems = hasBroker
                ? salesData.Where(item => item.Id != (short)OfferingEnum.WaterEquipment)
                : salesData;

            return new SaleHeaderOutputDto
            {
                HasBroker = hasBroker,
                BrokerAmount = brokerItems.Sum(item => item.Amount),
                BrokerItemCount = brokerItems.Count(),
                CompanyAmount = companyItems.Sum(item => item.Amount),
                CompanyDiscountAmount = companyItems.Sum(item => item.Discount),
                CompanyFinalAmount = companyItems.Sum(item => item.FinalAmount),
                CompanyItemCount = companyItems.Count(),
                SumAmount = salesData.Sum(item => item.Amount),
                PayableAmount = salesData.Sum(item => item.FinalAmount),
                ItemCount = salesData.Count()
            };
        }

        private async Task<ICollection<SaleDataOutputDto>> CalculateInstallationAndEquipment(SaleInputDto inputDto)
        {
            List<SaleDataOutputDto> items = new();
            if (inputDto.PriceWater)
                items.AddRange(await CalculateInstallationAndEquipmentByDiameter(isWater: true, meterDiameterId: inputDto.WaterDiameterId));

            if (inputDto.PriceSewage && HasSiphon(inputDto))
            {
                items.AddRange(await CalculateInstallationAndEquipmentByDiameter(isWater: false, meterDiameterId: inputDto.SiphonDiameterId));
            }

            return items;
        }

        private async Task<IEnumerable<SaleDataOutputDto>> CalculateArticle11(SaleInputDto inputDto)
        {
            if (IsVillage(inputDto.ZoneId) || (!inputDto.PriceWater && (!inputDto.PriceSewage || !HasSiphon(inputDto))))
            {
                return Array.Empty<SaleDataOutputDto>();
            }

            Article11OutputDto rates = await GetArticle11Data(inputDto);
            List<SaleDataOutputDto> items = new();
            if (inputDto.PriceWater)
            {
                long waterAmount = inputDto.HasWaterArticle11 ? CalculateWaterArticle11(inputDto, rates) : 0;
                items.Add(await CreateSaleItemAsync(OfferingEnum.WaterArticle11, waterAmount));
            }
            if (inputDto.PriceSewage && HasSiphon(inputDto))
            {
                long? sewageAmount = inputDto.HasSewageArticle11 ? CalculateSewageArticle11(inputDto, rates) : 0;
                items.Add(await CreateSaleItemAsync(OfferingEnum.SewageArticle11, sewageAmount));
            }
            return items;
        }

        private long CalculateWaterArticle11(SaleInputDto input, Article11OutputDto rates)
        {
            if (SaleRuleChecker.IsDomesticCommercial(input.UsageId))
            {
                return rates.DomesticWaterAmount * input.DomesticUnit
                    + rates.NonDomesticWaterAmount * input.ContractualCapacity;
            }

            if (SaleRuleChecker.IsDomesticOrResidence(input.UsageId))
            {
                return rates.DomesticWaterAmount * input.DomesticUnit;
            }

            return rates.NonDomesticWaterAmount * input.ContractualCapacity;
        }

        private long? CalculateSewageArticle11(SaleInputDto input, Article11OutputDto rates)
        {
            if (SaleRuleChecker.IsDomesticCommercial(input.UsageId))
            {
                return rates.DomesticSewageAmount * input.SewageDomesticUnit
                    + rates.NonDomesticSewageAmount * input.SewageContractualCapacity;
            }

            if (SaleRuleChecker.IsDomesticOrResidence(input.UsageId))
            {
                return rates.DomesticSewageAmount * input.SewageDomesticUnit;
            }

            return rates.NonDomesticSewageAmount * input.SewageContractualCapacity;
        }

        private async Task<ICollection<SaleDataOutputDto>> CalculateSubscription(SaleInputDto inputDto)
        {
            AdjustmentFactorGetDto rates = await _adjustmentFactorQueryService.Get(inputDto.ZoneId);
            List<SaleDataOutputDto> items = new();
            long waterAmount = 0;
            if (inputDto.PriceWater)
            {
                waterAmount = CalculateWaterSubscription(inputDto, rates);
                items.Add(await CreateSaleItemAsync(OfferingEnum.WaterSubscription, waterAmount));
            }
            if (inputDto.PriceSewage && HasSiphon(inputDto))
            {
                long sewageAmount = CalculateSewageSubscription(inputDto, rates);
                items.Add(await CreateSaleItemAsync(OfferingEnum.SewageSubscription, sewageAmount));
            }
            else if (inputDto.PriceWater && inputDto.PriceSewage && !HasSiphon(inputDto))
            {
                // Article 2 is based on the water subscription BEFORE discounts.
                items.Add(await GetSewageArticle2(inputDto.ZoneId, waterAmount));
            }
            return items;
        }

        private long CalculateWaterSubscription(SaleInputDto input, AdjustmentFactorGetDto rates)
        {
            long domestic = rates.Price * input.DomesticUnit;
            long capacityAmount = (long)(rates.AdjustmentFactor * NonDomesticAdjustmentFactor * input.ContractualCapacity);
            long nonDomestic = capacityAmount + (NonDomesticFixedAmount * input.CommertialUnit);

            if (SaleRuleChecker.IsDomestic(input.UsageId)) return domestic;
            if (SaleRuleChecker.IsCommercial(input.UsageId)) return domestic + nonDomestic;
            return nonDomestic;
        }

        private long CalculateSewageSubscription(SaleInputDto input, AdjustmentFactorGetDto rates)
        {
            long domestic = rates.Price * input.SewageDomesticUnit;
            long capacityAmount = (long)(rates.AdjustmentFactor * NonDomesticAdjustmentFactor * input.SewageContractualCapacity);
            long nonDomestic = capacityAmount + (NonDomesticFixedAmount * input.SewageCommertialUnit);

            if (SaleRuleChecker.IsDomestic(input.UsageId)) return (long)(domestic * DomesticSewageMultiplier);
            if (SaleRuleChecker.IsCommercial(input.UsageId)) return (long)((domestic * DomesticSewageMultiplier) + nonDomestic);
            return (long)(nonDomestic * NonDomesticSewageMultiplier);
        }

        private async Task<ICollection<SaleDataOutputDto>> CalculateInstallationAndEquipmentByDiameter(bool isWater, short? meterDiameterId)
        {
            short meterDiameter = meterDiameterId ?? 0;
            if (!isWater)
            {
                meterDiameter = GetSewageDiameterId(meterDiameterId);
            }

            InstallationAndEquipmentGetDto installationAndEquipment = new InstallationAndEquipmentGetDto(isWater, meterDiameter, DateTime.Now.ToShortPersianDateString());
            InstallationAndEquipmentOutputDto installationAndEquipmentData = await _installationAndEquipmentService.Get(installationAndEquipment);
            SaleDataOutputDto installation = await CreateSaleItemAsync(isWater ? OfferingEnum.WaterInstallation : OfferingEnum.SewageInstalltion, installationAndEquipmentData.InstallationAmount);
            SaleDataOutputDto equipment = await CreateSaleItemAsync(isWater ? OfferingEnum.WaterEquipment : OfferingEnum.SewageEquipment, installationAndEquipmentData.EquipmentAmount);

            return new List<SaleDataOutputDto> { installation, equipment };
        }

        private short GetSewageDiameterId(short? diameter)
        {
            return diameter switch
            {
                100 => (short)SiphonDiameterEnum.siphon100,
                125 => (short)SiphonDiameterEnum.siphon125,
                150 => (short)SiphonDiameterEnum.siphon150,
                200 => (short)SiphonDiameterEnum.siphon200,
                _ => diameter.Value
            };
        }

        private async Task<SaleDataOutputDto> CreateSaleItemAsync(OfferingEnum offeringEnum, long? amount)
        {
            string title = (await _offeringQueryService.Get((short)offeringEnum)).Title;
            SaleDataOutputDto saleData = new((short)offeringEnum, title, amount, null, amount);

            return saleData;
        }

        private void ApplyDiscounts(SaleInputDto input, IEnumerable<SaleDataOutputDto> items)
        {
            if (!input.DiscountTypeId.HasValue || input.DiscountTypeId <= 0 || !SaleRuleChecker.IsDomesticOrCommercial(input.UsageId))
            {
                return;
            }
            if (!DiscountPercentList.TryGetValue(input.DiscountTypeId.Value, out float discountPercent))
            {
                return;
            }

            foreach (SaleDataOutputDto item in items)
            {
                bool waterItem = item.Id == (short)OfferingEnum.WaterArticle11 || item.Id == (short)OfferingEnum.WaterSubscription;
                bool sewageItem = item.Id == (short)OfferingEnum.SewageArticle11 || item.Id == (short)OfferingEnum.SewageSubscription;

                if (waterItem && input.IsWaterDiscount)
                {
                    ApplyDiscount(item, input.DomesticUnit, input, discountPercent, input.InheritedShare?.HasShare == true);
                }
                if (sewageItem && input.IsSewageDiscount)
                {
                    ApplyDiscount(item, input.SewageDomesticUnit, input, discountPercent, false);
                }
            }
        }

        private void ApplyDiscount(SaleDataOutputDto item, int unitCount, SaleInputDto input, float discountPercent, bool hasInheritedShare)
        {
            if (unitCount <= 0)
            {
                item.Discount = 0;
                item.FinalAmount = item.Amount;
                return;
            }

            // Keep integer division and the final float-to-long conversion in their original order.
            long discountPerUnit = item.Amount / unitCount;
            int discountCount = input.DiscountCount ?? 0;
            if (hasInheritedShare)
                discountCount = Math.Min(discountCount, unitCount);
            item.Discount = (long)(discountPerUnit * discountCount * discountPercent);
            item.FinalAmount = item.Amount - (item.Discount ?? 0);
            item.DiscountTypeId = input.DiscountTypeId.Value;
        }

        private async Task<SaleDataOutputDto> GetSewageArticle2(int zoneId, long amount)
        {
            SewageStateEnum sewageStateInfo = await _zoneQueryService.GetSewageState(zoneId, true);
            bool hasSewage = sewageStateInfo != SewageStateEnum.None;
            long article2Amount = hasSewage ? (long)(amount * 0.1f) : 0;

            //79  -> Which Db??
            SaleDataOutputDto article2 = new(79, Article2Title, article2Amount, 0, article2Amount);

            return article2;
        }

        private async Task Validate(SaleInputDto inputDto, CancellationToken cancellationToken)
        {
            await InputValidate(inputDto, cancellationToken);
            await DataValidate(inputDto);
        }

        private async Task InputValidate(SaleInputDto inputDto, CancellationToken cancellationToken)
        {
            ValidationResult validationResult = await _validator.ValidateAsync(inputDto, cancellationToken);
            if (!validationResult.IsValid)
            {
                string message = string.Join(", ", validationResult.Errors.Select(x => x.ErrorMessage));
                throw new CustomValidationException(message);
            }
        }

        private async Task DataValidate(SaleInputDto inputDto)
        {
            if (!IsVillage(inputDto.ZoneId))
            {
                if (!await _article11QueryService.ZoneValidation(inputDto.ZoneId))
                {
                    throw new SaleException(ExceptionLiterals.InvalidZoneId);
                }
                if (!await _article11QueryService.ZoneWithBlockValidation(inputDto.ZoneId, inputDto.Block))
                {
                    throw new SaleException(ExceptionLiterals.InvalicZoneIdWithBlock);
                }
            }
            if (inputDto.PriceWater && SaleRuleChecker.IsDomesticOrResidence(inputDto.UsageId) && inputDto.DomesticUnit == 0)
            {
                throw new SaleException(ExceptionLiterals.InvalidDomesticUnit);
            }
        }

        private async Task<Article11OutputDto> GetArticle11Data(SaleInputDto inputDto)
        {
            Article11GetDto article11Dto = new Article11GetDto(inputDto.ZoneId, string.IsNullOrWhiteSpace(inputDto.Block) ? null : inputDto.Block, DateTime.Now.ToShortPersianDateString());
            return await _article11QueryService.Get(article11Dto, true);
        }

        private bool HasSiphon(SaleInputDto input) => input.SiphonDiameterId != null && input.SiphonDiameterId > 0;
        private bool IsVillage(int zoneId) => zoneId > 140000;
        private Dictionary<int, float> DiscountPercentList
        {
            get
            {
                return new Dictionary<int, float>()
                {
                    { (int)DiscountTypeEnum.KhanevadeShohada , 1f },
                    { (int)DiscountTypeEnum.Janbazan , 1f },
                    { (int)DiscountTypeEnum.Behzisti , 1f },
                    { (int)DiscountTypeEnum.KomiteEmdad , 1f },
                    { (int)DiscountTypeEnum.Razmandegan , 1f },
                    { (int)DiscountTypeEnum.KhanevadeJanbazVaAzadeMotovafi , 1f },
                    { (int)DiscountTypeEnum.KhayerinMaskanSaz , 1f },
                    { (int)DiscountTypeEnum.JavaniJamiyat2 , 0.7f },
                    { (int)DiscountTypeEnum.JavaniJamiyat1 , 0.5f }
                };
            }
        }
    }
}
