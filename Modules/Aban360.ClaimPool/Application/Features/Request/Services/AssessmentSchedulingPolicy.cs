using Aban360.ClaimPool.Domain.Features.Request.Dto.Queries;
using DNTPersianUtils.Core;

namespace Aban360.ClaimPool.Application.Features.Request.Services;

public static class AssessmentSchedulingPolicy
{
    public static async Task<(int Code, string Date)> FindFirstAvailableAsync(DateTime today,
        IEnumerable<AssessmentScaduleGetDto> schedules, IReadOnlySet<string> holidays,
        IReadOnlySet<(int, string)> daysOff, Func<int, string, Task<int>> countWorks)
    {
        AssessmentScaduleGetDto[] active = schedules.Where(s => s.IsActive && s.AssessmentCode > 0)
            .OrderBy(s => s.AssessmentCode).ToArray();
        for (int offset = 1; offset <= 42; offset++)
        {
            DateTime day = today.Date.AddDays(offset);
            if (day.DayOfWeek == DayOfWeek.Friday)
                continue;
            string date = day.ToShortPersianDateString();
            if (holidays.Contains(date))
                continue;
            foreach (AssessmentScaduleGetDto schedule in active)
            {
                int capacity = day.DayOfWeek switch
                {
                    DayOfWeek.Saturday => schedule.Day0,
                    DayOfWeek.Sunday => schedule.Day1,
                    DayOfWeek.Monday => schedule.Day2,
                    DayOfWeek.Tuesday => schedule.Day3,
                    DayOfWeek.Wednesday => schedule.Day4,
                    DayOfWeek.Thursday => schedule.Day5,
                    _ => 0
                };
                if (capacity > 0 && !daysOff.Contains((schedule.AssessmentCode, date)) &&
                    await countWorks(schedule.AssessmentCode, date) < capacity)
                    return (schedule.AssessmentCode, date);
            }
        }
        return (0, string.Empty);
    }
}
