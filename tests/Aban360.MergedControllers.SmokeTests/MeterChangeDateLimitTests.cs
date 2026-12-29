using System.Reflection;
using Aban360.Common.BaseEntities;
using Aban360.Common.Db.Services;
using Aban360.Common.Exceptions;
using Aban360.OldCalcPool.Application.Features.Processing.Services;
using Aban360.OldCalcPool.Application.Features.Processing.Validations;
using Aban360.OldCalcPool.Domain.Features.Processing.Dto.Commands;
using Aban360.OldCalcPool.Persistence.Constants;
using Aban360.OldCalcPool.Persistence.Features.Db70.Queries.Contracts;
using Aban360.OldCalcPool.Persistence.Features.Processing.Queries.Contracts;
using DNTPersianUtils.Core;
using Xunit;

public sealed class MeterChangeDateLimitTests
{
    [Theory]
    [InlineData(-6, 0, true)]
    [InlineData(-12, 0, true)]
    [InlineData(-24, 0, true)]
    [InlineData(-24, -1, false)]
    [InlineData(0, 0, true)]
    [InlineData(0, 1, false)]
    public async Task RegistrationAllowsDatesWithinLast24Months(int months, int days, bool allowed)
    {
        int memberLookups = 0;
        Type type = typeof(IMeterChangeService).Assembly.GetTypes().Single(t => t.Name == "MeterChangeService");
        IMeterChangeService service = (IMeterChangeService)Activator.CreateInstance(type,
            ScopeDependencyProxy.For(typeof(ICommonMemberQueryService), (_, args) =>
            {
                memberLookups++;
                return args[0] is string
                    ? (object)Task.FromResult<ZoneIdAndCustomerNumber?>(new(131302, 123))
                    : Task.FromResult<MemberInfoGetDto?>(new() { ZoneId = 131302, CustomerNumber = 123 });
            }),
            ScopeDependencyProxy.For(typeof(IChangeMeterCauseQueryService), (_, _) => Task.FromResult(new NumericDictionary(2, "Test"))),
            new MeterChangeValidator(), new ConfigurationBuilder().Build(),
            ScopeDependencyProxy.For(typeof(ITavizQueryService), (method, _) => throw new InvalidOperationException(method.Name)))!;
        MeterChangeInputDto input = new()
        {
            BillId = "12345630218", BodySerial = "TEST-001", MeterNumber = 0, ChangeCauseId = 2,
            MeterChangeDateJalali = DateTime.Today.AddMonths(months).AddDays(days).ToShortPersianDateString(),
            IsConfirm = false
        };
        if (allowed)
        {
            await service.CreateAsync(input, default);
            Assert.Equal(2, memberLookups);
        }
        else
        {
            InvalidDateException error = await Assert.ThrowsAsync<InvalidDateException>(() => service.CreateAsync(input, default));
            Assert.Equal(months == -24 ? Exceptionliterals.InvalidMeterChangeDateLimit(24) : Exceptionliterals.InvalidDateMoreThanCurrentDay, error.Message);
            Assert.Equal(0, memberLookups);
        }
    }
}
