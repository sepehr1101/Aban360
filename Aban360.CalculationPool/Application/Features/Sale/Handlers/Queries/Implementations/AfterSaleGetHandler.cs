using Aban360.CalculationPool.Application.Features.Sale.Handlers.Queries.Contracts;
using Aban360.CalculationPool.Domain.Constants;
using Aban360.CalculationPool.Application.Features.Sale.Helpers;
using Aban360.CalculationPool.Domain.Features.Sale.Dto.Input;
using Aban360.CalculationPool.Domain.Features.Sale.Dto.Output;
using Aban360.CalculationPool.Persistence.Features.Sale.Queries.Contracts;
using Aban360.ClaimPool.Domain.Constants;
using Aban360.ClaimPool.Persistence.Features.Land.Queries.Contracts;
using Aban360.Common.BaseEntities;
using Aban360.Common.Exceptions;
using Aban360.Common.Extensions;
using Aban360.Common.Literals;
using Aban360.OldCalcPool.Domain.Features.Rules.Dto.Queries;
using Aban360.OldCalcPool.Persistence.Features.Rules.Queries.Contracts;
using Aban360.ReportPool.GatewayAdhoc.Features.ConsumersInfo.Contracts;
using FluentValidation;
using FluentValidation.Results;

namespace Aban360.CalculationPool.Application.Features.Sale.Handlers.Queries.Implementations
{
    public class AfterSaleGetHandler : IAfterSaleGetHandler
    {
        private readonly ISaleGetHandler _saleGetHandler;
        private readonly IEquipmentBrokerAndZoneQueryService _equipmentBrokerAndZoneQueryService;
        private readonly IOfferingQueryService _offeringQueryService;
        private readonly ITable3QueryService _table3QueryService;
        private readonly IZoneAddHoc _zoneAddHoc;
        private readonly IT51QueryService _zoneQueryService;
        private readonly IValidator<AfterSaleInputDto> _validator;
        private const string ReportTitle = "پس از فروش";
        private const string Article2Title = "تبصره 2";
        private const string TaxTitle = "مالیات بر ارزش افزوده";
        private const short TaxOfferingId = 550;
        private const short MeterLevelChangeOfferingId = 304;
        private const float RemoveBranchRefundMultiplier = 0.5f;
        private const float OtherRefundMultiplier = 0.3f;
        public AfterSaleGetHandler(
            ISaleGetHandler saleGetHandler,
            IEquipmentBrokerAndZoneQueryService equipmentBrokerAndZoneQueryService,
            IOfferingQueryService offeringQueryService,
            ITable3QueryService table3QueryService,
            IZoneAddHoc zoneAddHoc,
            IT51QueryService zoneQueryService,
            IValidator<AfterSaleInputDto> validator)
        {
            _saleGetHandler = saleGetHandler;
            _saleGetHandler.NotNull(nameof(saleGetHandler));

            _equipmentBrokerAndZoneQueryService = equipmentBrokerAndZoneQueryService;
            _equipmentBrokerAndZoneQueryService.NotNull(nameof(equipmentBrokerAndZoneQueryService));

            _offeringQueryService = offeringQueryService;
            _offeringQueryService.NotNull(nameof(offeringQueryService));

            _table3QueryService = table3QueryService;
            _table3QueryService.NotNull(nameof(table3QueryService));

            _zoneAddHoc = zoneAddHoc;
            _zoneAddHoc.NotNull(nameof(zoneAddHoc));

            _zoneQueryService = zoneQueryService;
            _zoneQueryService.NotNull(nameof(zoneQueryService));

            _validator = validator;
            _validator.NotNull(nameof(validator));
        }

        public async Task<FlatReportOutput<SaleHeaderOutputDto, AfterSaleDataOutputDto>> Handle(AfterSaleInputDto input, CancellationToken cancellationToken)
        {
            await ValidateAsync(input, cancellationToken);

            IEnumerable<SaleDataOutputDto> previousSale = await CalculateSelectedSaleAsync(input, input.PreviousData, cancellationToken);
            IEnumerable<SaleDataOutputDto> currentSale = await CalculateSelectedSaleAsync(input, input.CurrentData, cancellationToken);

            AfterSaleDataOutputDto data = await CalculateSaleDifferencesAsync(input, previousSale, currentSale);
            data = await AddAdditionalChargesAsync(input, data);
            ApplyRefundRules(input, data.DifferentValue);

            SaleHeaderOutputDto header = await CalculateHeaderAsync(data, input);
            return new FlatReportOutput<SaleHeaderOutputDto, AfterSaleDataOutputDto>(ReportTitle, header, data);
        }

        private async Task<IEnumerable<SaleDataOutputDto>> CalculateSelectedSaleAsync(AfterSaleInputDto request, AfterSaleItemsInputDto side, CancellationToken cancellationToken)
        {
            bool priceWater = AfterSaleServiceRules.RequiresWaterPricing(request.CompanyServiceIds);
            bool priceSewage = AfterSaleServiceRules.RequiresSewagePricing(request.CompanyServiceIds);
            if (!priceWater && (!priceSewage || !HasSiphon(side.SiphonDiameterId)))
                return Array.Empty<SaleDataOutputDto>();

            SaleInputDto saleInput = CreateSaleInput(side, request.ZoneId, request.Block, request.HasWaterArticle11, request.HasSewageArticle11);
            saleInput.PriceWater = priceWater;
            saleInput.PriceSewage = priceSewage;
            ReportOutput<SaleHeaderOutputDto, SaleDataOutputDto> sale = await _saleGetHandler.Handle(saleInput, cancellationToken);
            return sale.ReportData.Where(item => item.Id switch
            {
                (short)OfferingEnum.WaterSubscription or (short)OfferingEnum.WaterInstallation or (short)OfferingEnum.WaterEquipment or (short)OfferingEnum.WaterArticle11 => priceWater,
                (short)OfferingEnum.SewageSubscription or (short)OfferingEnum.SewageInstalltion or (short)OfferingEnum.SewageEquipment or (short)OfferingEnum.SewageArticle11 => priceSewage,
                _ => false
            });
        }

        private async Task<AfterSaleDataOutputDto> CalculateSaleDifferencesAsync(AfterSaleInputDto input, IEnumerable<SaleDataOutputDto> previousSale, IEnumerable<SaleDataOutputDto> currentSale)
        {
            // Fixed order of the eight sale items in each report column. Missing items have zero amounts.
            OfferingEnum[] orderedOfferings =
            [
                OfferingEnum.WaterSubscription, OfferingEnum.SewageSubscription,
                OfferingEnum.WaterInstallation, OfferingEnum.SewageInstalltion,
                OfferingEnum.WaterEquipment, OfferingEnum.SewageEquipment,
                OfferingEnum.WaterArticle11, OfferingEnum.SewageArticle11
            ];
            List<short> offeringIds = orderedOfferings.Select(offering => (short)offering).ToList();
            IEnumerable<NumericDictionary> offerings = await _offeringQueryService.Get(offeringIds);
            Dictionary<short, string> titles = new();
            foreach (OfferingEnum offering in orderedOfferings)
            {
                titles.Add((short)offering, GetOfferingTitle(offerings, offering));
            }

            Dictionary<short, SaleDataOutputDto> previousById = previousSale.ToDictionary(item => item.Id);
            Dictionary<short, SaleDataOutputDto> currentById = currentSale.ToDictionary(item => item.Id);
            List<SaleDataOutputDto> previousItems = new();
            List<SaleDataOutputDto> currentItems = new();
            List<SaleDataOutputDto> differentItems = new();

            bool waterDiameterChanged = HasDiameterChange(input.PreviousData.WaterDiameterId, input.CurrentData.WaterDiameterId);
            bool sewageDiameterChanged = HasDiameterChange(input.PreviousData.SiphonDiameterId, input.CurrentData.SiphonDiameterId);
            foreach (OfferingEnum offering in orderedOfferings)
            {
                short id = (short)offering;
                SaleDataOutputDto previousItem = CreateComparisonItem(id, titles[id], previousById);
                SaleDataOutputDto currentItem = CreateComparisonItem(id, titles[id], currentById);

                // For a diameter change, charge the full new installation/equipment amount instead of the difference.
                bool chargeFullCurrentAmount = offering switch
                {
                    OfferingEnum.WaterInstallation or OfferingEnum.WaterEquipment => waterDiameterChanged,
                    OfferingEnum.SewageInstalltion or OfferingEnum.SewageEquipment => sewageDiameterChanged,
                    _ => false
                };
                previousItems.Add(previousItem);
                currentItems.Add(currentItem);
                differentItems.Add(CalculateItemDifference(previousItem, currentItem, chargeFullCurrentAmount));
            }

            return new AfterSaleDataOutputDto(previousItems, currentItems, differentItems);
        }

        private SaleDataOutputDto CreateComparisonItem(short id, string title, Dictionary<short, SaleDataOutputDto> saleById)
        {
            if (saleById.TryGetValue(id, out SaleDataOutputDto? item))
            {
                // Preserve the existing report behavior: discount amounts are copied, not DiscountTypeId.
                return new SaleDataOutputDto(item.Id, title, item.Amount, item.Discount, item.FinalAmount);
            }
            return new SaleDataOutputDto(id, title, 0, 0, 0);
        }

        private SaleDataOutputDto CalculateItemDifference(SaleDataOutputDto previous, SaleDataOutputDto current, bool chargeFullCurrentAmount)
        {
            if (chargeFullCurrentAmount)
            {
                return new SaleDataOutputDto(previous.Id, previous.Title, current.Amount, current.Discount, current.FinalAmount, current.DiscountTypeId);
            }

            return new SaleDataOutputDto(previous.Id, previous.Title,
                current.Amount - previous.Amount,
                (current.Discount ?? 0) - (previous.Discount ?? 0),
                current.FinalAmount - previous.FinalAmount,
                current.DiscountTypeId);
        }

        private async Task<AfterSaleDataOutputDto> AddAdditionalChargesAsync(AfterSaleInputDto input, AfterSaleDataOutputDto saleDifferences)
        {
            Table3InputDto table3Input = new(input.ZoneId, input.CurrentData.UsageId, GetTable3ServiceIds(input.CompanyServiceIds));
            IEnumerable<Table3GetDto> table3Items = await _table3QueryService.Get(table3Input);
            List<SaleDataOutputDto> previousItems = saleDifferences.PreviousValue.ToList();
            List<SaleDataOutputDto> currentItems = saleDifferences.CurrentValue.ToList();
            List<SaleDataOutputDto> differentItems = saleDifferences.DifferentValue.ToList();

            if (table3Items is not null && table3Items.Count() > 0)
            {
                foreach (Table3GetDto item in table3Items)
                {
                    SaleDataOutputDto charge = new((short)item.CompanyServiceId, item.CompanyServiceTitle, item.Price, 0, item.Price);
                    AddCharge(previousItems, currentItems, differentItems, charge);
                }
            }

            // Tax and Article 2 are calculated on the amounts before applying refund rules.
            SaleDataOutputDto tax = CalculateTax(input, differentItems);
            AddCharge(previousItems, currentItems, differentItems, tax);

            if (!HasSiphon(input.CurrentData.SiphonDiameterId))
            {
                long waterSubscription = saleDifferences.DifferentValue.FirstOrDefault(item => item.Id == (short)OfferingEnum.WaterSubscription)!.FinalAmount;
                SaleDataOutputDto article2 = AfterSaleServiceRules.RequiresSewagePricing(input.CompanyServiceIds)
                    ? await CalculateSewageArticle2Async(input.ZoneId, waterSubscription)
                    : new SaleDataOutputDto(79, Article2Title, 0, 0, 0);
                AddCharge(previousItems, currentItems, differentItems, article2);
            }

            return new AfterSaleDataOutputDto(previousItems, currentItems, differentItems);
        }

        private void AddCharge(List<SaleDataOutputDto> previous, List<SaleDataOutputDto> current, List<SaleDataOutputDto> difference, SaleDataOutputDto charge)
        {
            previous.Add(new SaleDataOutputDto(charge.Id, charge.Title, 0, 0, 0));
            current.Add(new SaleDataOutputDto(charge.Id, charge.Title, 0, 0, 0));
            difference.Add(charge);
        }

        private ICollection<int> GetTable3ServiceIds(ICollection<int> selectedServiceIds)
        {
            List<int> table3Ids = new();
            foreach (int serviceId in selectedServiceIds)
            {
                switch ((CompanyServiceEnum)serviceId)
                {
                    case CompanyServiceEnum.IsTaqirNam:
                        table3Ids.Add(301);
                        break;
                    case CompanyServiceEnum.QatVaslEnsheab:
                        table3Ids.Add(303);
                        break;
                    case CompanyServiceEnum.TaqirSathCounter:
                        table3Ids.Add(MeterLevelChangeOfferingId);
                        break;
                    case CompanyServiceEnum.JabejaiiKontor:
                        table3Ids.Add(308);
                        break;
                }
            }
            return table3Ids;
        }

        private SaleDataOutputDto CalculateTax(AfterSaleInputDto input, IEnumerable<SaleDataOutputDto> items)
        {
            long taxableAmount = 0;
            IEnumerable<CompanyServiceEnum> selectedServices = GetAfterSaleCompanyServiceSelected(input.CompanyServiceIds);
            if (selectedServices.Contains(CompanyServiceEnum.IsTaqirQotrEnsheab))
            {
                taxableAmount += GetChargeAmount(items, (short)OfferingEnum.WaterInstallation);
            }
            if (selectedServices.Contains(CompanyServiceEnum.TaqirQotrSifoon) && input.PreviousData.SiphonDiameterId.HasValue)
            {
                taxableAmount += GetChargeAmount(items, (short)OfferingEnum.SewageInstalltion);
            }
            if (selectedServices.Contains(CompanyServiceEnum.TaqirSathCounter))
            {
                SaleDataOutputDto? meterLevelCharge = items.FirstOrDefault(item => item.Id == MeterLevelChangeOfferingId);
                if (meterLevelCharge is null)
                {
                    throw new AfterSaleException("تعرفه تغییر سطح کنتور (کد مالی 304) برای این درخواست تعریف نشده است.");
                }
                taxableAmount += meterLevelCharge.FinalAmount;
            }
            if (selectedServices.Contains(CompanyServiceEnum.IsTaqirNam))
            {
                taxableAmount += GetChargeAmount(items, 301);
            }

            long taxAmount = (long)(taxableAmount * 0.1f);
            return new SaleDataOutputDto(TaxOfferingId, TaxTitle, taxAmount, 0, taxAmount);
        }

        private long GetChargeAmount(IEnumerable<SaleDataOutputDto> items, short id)
        {
            // Keep the existing missing-item failure rather than silently treating a taxable charge as zero.
            return items.FirstOrDefault(item => item.Id == id)!.FinalAmount;
        }

        private async Task<SaleDataOutputDto> CalculateSewageArticle2Async(int zoneId, long waterSubscription)
        {
            SewageStateEnum sewageState = await _zoneQueryService.GetSewageState(zoneId, true);
            long amount = sewageState == SewageStateEnum.None ? 0 : (long)(waterSubscription * 0.1f);
            return new SaleDataOutputDto(79, Article2Title, amount, 0, amount);
        }

        private void ApplyRefundRules(AfterSaleInputDto input, IEnumerable<SaleDataOutputDto> items)
        {
            foreach (SaleDataOutputDto item in items)
            {
                if (item.FinalAmount >= 0)
                {
                    continue;
                }

                // Only subscription amounts may be refunded; the original Amount and Discount stay unchanged.
                if (item.Id == (short)OfferingEnum.WaterSubscription || item.Id == (short)OfferingEnum.SewageSubscription)
                {
                    float multiplier = input.CompanyServiceIds.Contains((int)CompanyServiceEnum.BarchidanEnsheab)
                        ? RemoveBranchRefundMultiplier : OtherRefundMultiplier;
                    item.FinalAmount = (long)(item.FinalAmount * multiplier);
                }
                else
                {
                    item.FinalAmount = 0;
                }
            }
        }

        private async Task<SaleHeaderOutputDto> CalculateHeaderAsync(AfterSaleDataOutputDto data, AfterSaleInputDto input)
        {
            bool hasBroker = input.CurrentData.HasWaterBroker ?? (await _equipmentBrokerAndZoneQueryService.Get(input.ZoneId)) is { Id: > 0 };
            IEnumerable<SaleDataOutputDto> differentItems = data.DifferentValue;
            IEnumerable<SaleDataOutputDto> brokerItems = hasBroker
                ? differentItems.Where(item => item.Id == (short)OfferingEnum.WaterEquipment)
                : Array.Empty<SaleDataOutputDto>();
            IEnumerable<SaleDataOutputDto> companyItems = hasBroker
                ? differentItems.Where(item => item.Id != (short)OfferingEnum.WaterEquipment)
                : differentItems;

            return new SaleHeaderOutputDto
            {
                HasBroker = hasBroker,
                BrokerAmount = brokerItems.Sum(item => item.Amount),
                BrokerItemCount = brokerItems.Count(),
                CompanyAmount = companyItems.Sum(item => item.Amount),
                CompanyDiscountAmount = companyItems.Sum(item => item.Discount),
                CompanyFinalAmount = companyItems.Sum(item => item.FinalAmount),
                CompanyItemCount = companyItems.Count(),
                SumAmount = differentItems.Sum(item => item.Amount),
                PayableAmount = differentItems.Sum(item => item.FinalAmount),
                ItemCount = differentItems.Count()
            };
        }

        private string GetOfferingTitle(IEnumerable<NumericDictionary> offerings, OfferingEnum offeringId)
        {
            NumericDictionary? item = offerings?.FirstOrDefault(offering => offering.Id == (short)offeringId);
            if (item is null)
            {
                throw new ReadingException(ExceptionLiterals.NotFoundOfferingId);
            }
            return item.Title.ToString();
        }

        private async Task ValidateAsync(AfterSaleInputDto input, CancellationToken cancellationToken)
        {
            ValidationResult validationResult = await _validator.ValidateAsync(input, cancellationToken);
            if (!validationResult.IsValid)
            {
                string message = string.Join(", ", validationResult.Errors.Select(error => error.ErrorMessage));
                throw new CustomValidationException(message);
            }
            ValidateSelectedServices(input);
        }

        private void ValidateSelectedServices(AfterSaleInputDto input)
        {
            int[] domesticUsageWithoutContractual = { 1, 34 };

            IEnumerable<CompanyServiceEnum> afterSaleCompanySelected = GetAfterSaleCompanyServiceSelected(input.CompanyServiceIds);
            if (input.PreviousData.WaterDiameterId != input.CurrentData.WaterDiameterId && !afterSaleCompanySelected.Contains(CompanyServiceEnum.IsTaqirQotrEnsheab))
            {
                throw new AfterSaleException(ExceptionLiterals.CheckCompanyService(ExceptionLiterals.ChangeWaterDiameter));
            }
            if (input.PreviousData.SiphonDiameterId is null && input.CurrentData.SiphonDiameterId is not null && !afterSaleCompanySelected.Contains(CompanyServiceEnum.IsAfterSaleEnsheabFazelab))
            {
                throw new AfterSaleException(ExceptionLiterals.CheckCompanyService(ExceptionLiterals.GetSewage));
            }
            if (input.PreviousData.SiphonDiameterId is not null && input.CurrentData.SiphonDiameterId is not null
                && input.PreviousData.SiphonDiameterId != input.CurrentData.SiphonDiameterId
                && !afterSaleCompanySelected.Contains(CompanyServiceEnum.TaqirQotrSifoon))
            {
                throw new AfterSaleException(ExceptionLiterals.CheckCompanyService(ExceptionLiterals.ChangeSiphonDiameter));
            }
            if (input.PreviousData.UsageId != input.CurrentData.UsageId && !afterSaleCompanySelected.Contains(CompanyServiceEnum.IsTaqirKarbari))
            {
                throw new AfterSaleException(ExceptionLiterals.CheckCompanyService(ExceptionLiterals.ChangeUsage));
            }
            if (!domesticUsageWithoutContractual.Contains(input.PreviousData.UsageId) && input.CurrentData.UsageId == 3 &&
                input.PreviousData.ContractualCapacity != input.CurrentData.ContractualCapacity && !afterSaleCompanySelected.Contains(CompanyServiceEnum.IsZarfiatQarardadi))
            {
                throw new AfterSaleException(ExceptionLiterals.CheckCompanyService(ExceptionLiterals.ChangeContractualCapacity));
            }
            if (input.PreviousData.DiscountTypeId.HasValue && input.PreviousData.DiscountTypeId.Value > 0 &&
                !input.PreviousData.DiscountCount.HasValue)
            {
                throw new AfterSaleException(ExceptionLiterals.InvalidDiscountCount);
            }
            if (input.CurrentData.DiscountTypeId.HasValue && input.CurrentData.DiscountTypeId.Value > 0 &&
                !input.CurrentData.DiscountCount.HasValue)
            {
                throw new AfterSaleException(ExceptionLiterals.InvalidDiscountCount);
            }
        }

        private SaleInputDto CreateSaleInput(AfterSaleItemsInputDto input, int zoneId, string? block, bool hasWaterArticle11, bool hasSewageArticle11)
        {
            return new SaleInputDto()
            {
                ZoneId = zoneId,
                UsageId = input.UsageId,
                Block = block,
                DiscountTypeId = input.DiscountTypeId,
                DiscountCount = input.DiscountCount,
                HasWaterBroker = input.HasWaterBroker,
                ContractualCapacity = input.ContractualCapacity,
                DomesticUnit = input.DomesticUnit,
                CommertialUnit = input.CommertialUnit,
                OtherUnit = input.OtherUnit,
                SewageContractualCapacity = input.SewageContractualCapacity,
                SewageDomesticUnit = input.SewageDomesticUnit,
                SewageCommertialUnit = input.SewageCommertialUnit,
                SewageOtherUnit = input.SewageOtherUnit,
                WaterDiameterId = input.WaterDiameterId,
                SiphonDiameterId = input.SiphonDiameterId,
                IsWaterDiscount = input.IsWaterDiscount,
                IsSewageDiscount = input.IsSewageDiscount,
                HasWaterArticle11 = hasWaterArticle11,
                HasSewageArticle11 = hasSewageArticle11
            };
        }

        private IEnumerable<CompanyServiceEnum> GetAfterSaleCompanyServiceSelected(ICollection<int> offeringIds)
        {
            return offeringIds.Select(id => (CompanyServiceEnum)id).ToList();
        }

        private bool HasDiameterChange(int? previousDiameter, int? currentDiameter)
        {
            // Previously, a missing diameter on either side was treated as a change (including null/null).
            return !previousDiameter.HasValue || !currentDiameter.HasValue || previousDiameter.Value != currentDiameter.Value;
        }

        private bool HasSiphon(int? siphonDiameterId) => siphonDiameterId != null && siphonDiameterId > 0;
    }
}
