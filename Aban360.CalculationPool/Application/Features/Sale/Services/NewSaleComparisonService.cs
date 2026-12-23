using Aban360.CalculationPool.Application.Features.Sale.Handlers.Queries.Contracts;
using Aban360.CalculationPool.Domain.Constants;
using Aban360.CalculationPool.Domain.Features.Sale.Dto.Input;
using Aban360.CalculationPool.Domain.Features.Sale.Dto.Output;
using Aban360.CalculationPool.Persistence.Features.Sale.Queries.Contracts;
using Aban360.ClaimPool.Domain.Constants;
using Aban360.ClaimPool.Domain.Features.Request.Dto.Queries;
using Aban360.ClaimPool.Persistence.Features.Land.Queries.Contracts;
using Aban360.ClaimPool.Persistence.Features.Request.Queries.Contracts;
using Aban360.Common.ApplicationUser;
using Aban360.Common.BaseEntities;
using Aban360.Common.Db.Services;
using Aban360.Common.Exceptions;
using Aban360.Common.Literals;
using DNTPersianUtils.Core;
using Microsoft.Extensions.Logging;
using System.Globalization;
using System.Text.RegularExpressions;

namespace Aban360.CalculationPool.Application.Features.Sale.Services;

public interface INewSaleComparisonService
{
    Task<NewSaleComparisonOutputDto> CompareAsync(NewSaleComparisonInputDto input, IAppUser appUser, CancellationToken cancellationToken);
}

internal sealed class NewSaleComparisonService(
    INewSaleComparisonQueryService queryService,
    IMoshtrakQueryService moshtrakQueryService,
    ISaleGetHandler saleGetHandler,
    IT51QueryService zoneQueryService,
    ICommonZoneService commonZoneService,
    IMotherQueryService motherQueryService,
    ILogger<NewSaleComparisonService> logger) : INewSaleComparisonService
{
    public async Task<NewSaleComparisonOutputDto> CompareAsync(NewSaleComparisonInputDto input, IAppUser appUser, CancellationToken cancellationToken)
    {
        ValidateInput(input);
        await commonZoneService.IsUserInZone(appUser, input.ZoneId);
        string tariffDate = DateTime.Now.ToShortPersianDateString();
        IEnumerable<NewSaleArchivedItemDto> archived = await queryService.Get(input, cancellationToken);
        List<NewSaleComparisonRowDto> rows = new();
        foreach (IGrouping<string, NewSaleArchivedItemDto> bill in archived.GroupBy(item => item.TrackNumber))
        {
            cancellationToken.ThrowIfCancellationRequested();
            rows.Add(await CompareBillAsync(input.ZoneId, bill.ToArray(), cancellationToken));
        }

        return new NewSaleComparisonOutputDto(input.ZoneId, input.FromDate, input.ToDate, tariffDate,
            rows.Count, rows.Count(row => row.HasMismatch.HasValue),
            rows.Count(row => row.HasMismatch == true), rows.Count(row => !row.HasMismatch.HasValue), rows);
    }

    private async Task<NewSaleComparisonRowDto> CompareBillAsync(int zoneId, NewSaleArchivedItemDto[] oldItems, CancellationToken cancellationToken)
    {
        NewSaleArchivedItemDto bill = oldItems[0];
        NewSaleComparisonRowDto result = new()
        {
            TrackNumber = bill.TrackNumber,
            ZoneId = zoneId,
            CustomerNumber = bill.CustomerNumber,
            CalculationDate = bill.FirstDate,
            PreviousAmount = oldItems.Any(item => !item.PreviousAmount.HasValue)
                ? null : oldItems.Sum(item => item.PreviousAmount!.Value)
        };
        if (!result.PreviousAmount.HasValue)
            return result with { Error = "مبلغ یا تخفیف یک یا چند آیتم قبلی نامشخص است." };
        if (bill.RequestCount != 1 || bill.MoshtrakId <= 0 || bill.CustomerCount != 1 ||
            string.IsNullOrWhiteSpace(bill.FirstDate) || bill.FirstDate != bill.LastDate)
            return result with { Error = "اطلاعات پرونده، ردیف مشترک یا تاریخ محاسبه قبلی یکتا نیست." };

        try
        {
            MoshtrakOutputDto request = await moshtrakQueryService.Get(bill.MoshtrakId, zoneId);
            if (request.ZoneId != zoneId || request.CustomerNumber != bill.CustomerNumber ||
                request.StringTrackNumber?.Trim() != bill.TrackNumber || !request.HasEnsheabAb)
                return result with { Error = "اطلاعات پرونده با قبض ثبت‌شده مطابقت ندارد." };

            result = result with { UsageId = request.UsageId };
            SewageStateEnum sewageState = await zoneQueryService.GetSewageState(zoneId, true);
            if (sewageState == SewageStateEnum.Must && !request.HasEnsheabFazelab)
                return result with { Error = ExceptionLiterals.MustSelectSewageOffering };
            if (sewageState == SewageStateEnum.None && request.HasEnsheabFazelab)
                return result with { Error = ExceptionLiterals.NoSelectSewageOffering };

            // Same inputs and validation as the sale workflow, but never call its persistence method.
            SaleInputDto input = await CalculationRequestPricingService.CreateNewSaleInputAsync(request, motherQueryService);
            result = result with { InheritedShare = input.InheritedShare };
            ReportOutput<SaleHeaderOutputDto, SaleDataOutputDto> calculated = await saleGetHandler.Handle(input, cancellationToken);
            IEnumerable<SaleDataOutputDto> companyItems = calculated.ReportData.Where(item =>
                request.BrokerId == 0 || item.Id != (short)OfferingEnum.WaterEquipment);
            return CompareItems(result, oldItems, companyItems);
        }
        catch (BaseException exception)
        {
            return result with { Error = exception.Message };
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            logger.LogWarning(exception, "Sale comparison failed for {ZoneId}/{TrackNumber}", zoneId, bill.TrackNumber);
            return result with { Error = "محاسبه مجدد این پرونده انجام نشد؛ جزئیات در لاگ سرور ثبت شده است." };
        }
    }

    internal static NewSaleComparisonRowDto CompareItems(NewSaleComparisonRowDto result,
        IEnumerable<NewSaleArchivedItemDto> oldItems, IEnumerable<SaleDataOutputDto> newItems)
    {
        SaleDataOutputDto[] calculatedItems = newItems.ToArray();
        Dictionary<int, long> previous = oldItems.GroupBy(item => item.ItemId)
            .ToDictionary(group => group.Key, group => group.Sum(item => item.PreviousAmount!.Value));
        Dictionary<int, long> current = calculatedItems.GroupBy(item => (int)item.Id)
            .ToDictionary(group => group.Key, group => group.Sum(item => item.FinalAmount));
        Dictionary<int, string> titles = calculatedItems.GroupBy(item => (int)item.Id)
            .ToDictionary(group => group.Key, group => group.First().Title);
        List<NewSaleComparisonItemDto> comparisons = new();
        foreach (int itemId in previous.Keys.Union(current.Keys).OrderBy(id => id))
        {
            long oldAmount = previous.GetValueOrDefault(itemId);
            long newAmount = current.GetValueOrDefault(itemId);
            long difference = newAmount - oldAmount;
            comparisons.Add(new(itemId, titles.GetValueOrDefault(itemId), oldAmount, newAmount, difference, difference != 0));
        }
        long currentTotal = comparisons.Sum(item => item.CurrentAmount);
        long totalDifference = currentTotal - result.PreviousAmount!.Value;
        return result with
        {
            CurrentAmount = currentTotal,
            Difference = totalDifference,
            HasMismatch = comparisons.Any(item => item.HasMismatch),
            HasTotalMismatch = totalDifference != 0,
            Items = comparisons
        };
    }

    private static void ValidateInput(NewSaleComparisonInputDto input)
    {
        if (input.ZoneId <= 0 || input.ZoneId == 140000)
            throw new CustomValidationException("کد ناحیه نامعتبر است.");
        if (!IsValidDate(input.FromDate) || !IsValidDate(input.ToDate) ||
            string.CompareOrdinal(input.FromDate, input.ToDate) > 0)
            throw new CustomValidationException("بازه تاریخ شمسی نامعتبر است. قالب تاریخ yyyy/MM/dd است.");
    }

    private static bool IsValidDate(string? value)
    {
        if (value is null || !Regex.IsMatch(value, @"\A[0-9]{4}/[0-9]{2}/[0-9]{2}\z"))
            return false;
        try
        {
            new PersianCalendar().ToDateTime(int.Parse(value[..4], CultureInfo.InvariantCulture),
                int.Parse(value.Substring(5, 2), CultureInfo.InvariantCulture),
                int.Parse(value.Substring(8, 2), CultureInfo.InvariantCulture), 0, 0, 0, 0);
            return true;
        }
        catch (ArgumentOutOfRangeException)
        {
            return false;
        }
    }
}
