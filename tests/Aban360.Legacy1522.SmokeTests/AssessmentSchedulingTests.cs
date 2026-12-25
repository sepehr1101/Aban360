using Aban360.ClaimPool.Application.Features.Request.Services;
using Aban360.ClaimPool.Domain.Features.Request.Dto.Queries;
using DNTPersianUtils.Core;
using Xunit;

public sealed class AssessmentSchedulingTests
{
    private static readonly DateTime Thursday = new(2026, 12, 24);
    private static string Date(int offset) => Thursday.AddDays(offset).ToShortPersianDateString();
    private static AssessmentScaduleGetDto Schedule(int code) => new()
    {
        AssessmentCode = code, IsActive = true, Day0 = 2, Day1 = 2, Day2 = 2,
        Day3 = 2, Day4 = 2, Day5 = 2, Day6 = 2
    };

    [Fact]
    public async Task SkipsFridayHolidayLeaveAndFullDay()
    {
        List<string> checkedDates = [];
        (int code, string date) = await AssessmentSchedulingPolicy.FindFirstAvailableAsync(Thursday, [Schedule(1)],
            new HashSet<string> { Date(2) }, new HashSet<(int, string)> { (1, Date(3)) },
            (_, day) => { checkedDates.Add(day); return Task.FromResult(day == Date(4) ? 2 : 1); });
        Assert.Equal((1, Date(5)), (code, date));
        Assert.Equal(new[] { Date(4), Date(5) }, checkedDates);
    }

    [Fact]
    public async Task UsesOnlyWorkingDaysAndActiveExaminers()
    {
        AssessmentScaduleGetDto inactive = Schedule(1) with { IsActive = false };
        AssessmentScaduleGetDto wednesday = new() { AssessmentCode = 2, IsActive = true, Day4 = 1 };
        Assert.Equal((2, Date(6)), await AssessmentSchedulingPolicy.FindFirstAvailableAsync(Thursday, [inactive, wednesday],
            new HashSet<string>(), new HashSet<(int, string)>(), (code, _) => { Assert.Equal(2, code); return Task.FromResult(0); }));
    }

    [Fact]
    public async Task ChoosesOtherExaminerWhenFirstIsFull()
    {
        Assert.Equal((2, Date(2)), await AssessmentSchedulingPolicy.FindFirstAvailableAsync(Thursday, [Schedule(2), Schedule(1)],
            new HashSet<string>(), new HashSet<(int, string)>(), (code, _) => Task.FromResult(code == 1 ? 2 : 0)));
    }

    [Fact]
    public async Task SearchesSixWeeksAndReturnsNoAppointmentWhenFull()
    {
        Assert.Equal((1, Date(42)), await AssessmentSchedulingPolicy.FindFirstAvailableAsync(Thursday, [Schedule(1)],
            new HashSet<string>(), new HashSet<(int, string)>(), (_, date) => Task.FromResult(date == Date(42) ? 0 : 2)));
        Assert.Equal((0, string.Empty), await AssessmentSchedulingPolicy.FindFirstAvailableAsync(Thursday, [Schedule(1)],
            new HashSet<string>(), new HashSet<(int, string)>(), (_, _) => Task.FromResult(2)));
    }
}
