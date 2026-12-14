using Aban360.Common.ApplicationUser;
using Aban360.Common.Exceptions;
using Aban360.Common.Literals;
using Aban360.OldCalcPool.Application.Features.WaterReturn.Handlers.Commands.Contracts;
using Aban360.OldCalcPool.Domain.Constants;
using Aban360.OldCalcPool.Domain.Features.Processing.Dto.Commands;
using Aban360.OldCalcPool.Domain.Features.WaterReturn.Dto.Queries;
using Aban360.UserPool.Domain.Features.Auth.Entities;
using Xunit;

public sealed class PartialRepeatReturnTests
{
    [Theory]
    [InlineData(true, 0, false, true)]
    [InlineData(false, 64, false, true)]
    [InlineData(false, 64, true, false)]
    [InlineData(false, 63, false, false)]
    [InlineData(false, 0, false, false)]
    public async Task ReturnedBoundaryBillsRequireRepeatPermission(bool admin, int roleId, bool expired, bool allowed)
    {
        ComparisonFixture fixture = CreateFixture(roleId, expired);
        foreach (BedBesCreateDto bill in fixture.Bills)
            bill.Del = true;

        if (allowed)
            Assert.NotNull(await Preview(fixture, admin));
        else
            Assert.Equal(ExceptionLiterals.InvalidFromDate,
                (await Assert.ThrowsAsync<ReturnedBillException>(() => Preview(fixture, admin))).Message);
    }

    [Theory]
    [InlineData(0, false)]
    [InlineData(64, true)]
    public async Task ReturnedBillInsideRangeRequiresRepeatPermission(int roleId, bool allowed)
    {
        ComparisonFixture fixture = CreateFixture(roleId);
        fixture.Bills[1].Del = true;

        if (allowed)
            Assert.NotNull(await Preview(fixture));
        else
            Assert.Equal(ExceptionLiterals.InvalidBillWithDel,
                (await Assert.ThrowsAsync<ReturnedBillException>(() => Preview(fixture))).Message);
    }

    [Theory]
    [InlineData(true, 0, false, true)]
    [InlineData(false, 64, false, true)]
    [InlineData(false, 64, true, false)]
    [InlineData(false, 63, false, false)]
    [InlineData(false, 0, false, false)]
    public async Task PreviousBurstPipeRepairUsesSamePermission(bool admin, int roleId, bool expired, bool allowed)
    {
        ComparisonFixture fixture = CreateFixture(roleId, expired);
        fixture.HasBurstPipeRepair = true;

        if (allowed)
            Assert.NotNull(await Preview(fixture, admin, ReturnCauseEnum.LooleTarakidegi));
        else
            Assert.Equal(ExceptionLiterals.InvalidReturn("Test"),
                (await Assert.ThrowsAsync<ReturnedBillException>(
                    () => Preview(fixture, admin, ReturnCauseEnum.LooleTarakidegi))).Message);
    }

    [Fact]
    public async Task OrdinaryUserCanReturnWhenNoBurstPipeRepairExists()
    {
        ComparisonFixture fixture = CreateFixture(0);
        Assert.NotNull(await Preview(fixture, cause: ReturnCauseEnum.LooleTarakidegi));
    }

    [Fact]
    public async Task Role64StillRequiresAnExistingBoundaryDate()
    {
        ComparisonFixture fixture = CreateFixture(64);
        fixture.Bills.RemoveAt(2);

        Assert.Equal(ExceptionLiterals.InvalidToDate,
            (await Assert.ThrowsAsync<ReturnedBillException>(() => Preview(fixture))).Message);
    }

    [Theory]
    [InlineData(true, 0)]
    [InlineData(false, 64)]
    public async Task RepeatedPartialRegistrationReachesBargeReservation(bool admin, int roleId)
    {
        ComparisonFixture fixture = CreateFixture(roleId);
        foreach (BedBesCreateDto bill in fixture.Bills)
            bill.Del = true;
        fixture.HasPendingReturn = true;
        InvalidOperationException stopBeforeWrite = new("Stop before reserving a barge number");
        fixture.OnReserveBarge = () => throw stopBeforeWrite;

        InvalidOperationException error = await Assert.ThrowsAsync<InvalidOperationException>(
            () => Handle(fixture, admin, isConfirm: true));
        Assert.Same(stopBeforeWrite, error);
    }

    private static ComparisonFixture CreateFixture(int roleId, bool expired = false)
    {
        return new ComparisonFixture(false, 2)
        {
            Roles = roleId == 0 ? [] :
                [new UserRole { RoleId = roleId, Role = new Role { ValidTo = expired ? new DateTime(2020, 1, 1) : null } }]
        };
    }

    private static Task<object> Preview(ComparisonFixture fixture, bool admin = false,
        ReturnCauseEnum cause = ReturnCauseEnum.EshtebahGheraat) => Handle(fixture, admin, cause);

    private static async Task<object> Handle(ComparisonFixture fixture, bool admin,
        ReturnCauseEnum cause = ReturnCauseEnum.EshtebahGheraat, bool isConfirm = false)
    {
        IReturnBillPartialHandler handler = (IReturnBillPartialHandler)fixture.Create("ReturnBillPartialHandler");
        return await handler.Handle(new ReturnBillPartialInputDto
        {
            BillId = fixture.Customer.BillId,
            FromDateJalali = "1404/01/01",
            ToDateJalali = "1404/04/01",
            ReturnCauseId = (int)cause,
            IsConfirm = isConfirm,
            CalculationType = ReturnedBillCalculationTypeEnum.UserInput,
            UserInput = 10.25f
        }, new AppUserManual { IsAdmin = admin }, CancellationToken.None);
    }
}
