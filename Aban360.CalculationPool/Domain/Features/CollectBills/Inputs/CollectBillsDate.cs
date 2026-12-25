using Aban360.Common.Exceptions;
using System.Globalization;

namespace Aban360.CalculationPool.Domain.Features.CollectBills.Inputs;

public static class CollectBillsDate
{
    public static DateTime Parse(string? value)
    {
        if (value is null || value.Length != 10 || value[4] != '/' || value[7] != '/' ||
            !int.TryParse(value[..4], NumberStyles.None, CultureInfo.InvariantCulture, out int year) ||
            !int.TryParse(value.Substring(5, 2), NumberStyles.None, CultureInfo.InvariantCulture, out int month) ||
            !int.TryParse(value.Substring(8, 2), NumberStyles.None, CultureInfo.InvariantCulture, out int day))
            throw new InvalidBillCommandException("تاریخ باید به صورت yyyy/MM/dd باشد.");
        try { return new PersianCalendar().ToDateTime(year, month, day, 0, 0, 0, 0); }
        catch (ArgumentOutOfRangeException) { throw new InvalidBillCommandException("تاریخ شمسی نامعتبر است."); }
    }

    public static DateTime NotFuture(DateTime date)
    {
        if (date.Date < new PersianCalendar().MinSupportedDateTime.Date || date.Date > DateTime.Today) throw new InvalidBillCommandException("تاریخ قبوض نمی‌تواند در آینده باشد.");
        return date.Date;
    }

    public static DateTime FromOffset(int day)
    {
        DateTime now = DateTime.Now;
        DateTime today = now.Date;
        if (day > 0 || day < -(today - new PersianCalendar().MinSupportedDateTime.Date).Days)
            throw new InvalidBillCommandException("فاصله تاریخ قبوض نامعتبر است.");
        return now.AddDays(day);
    }
}

public record CollectBillsDateRangeInputDto(string FromDateJalali, string ToDateJalali);
public record CollectBillsDateSendResult(string DateJalali, string Status, string? Message);


