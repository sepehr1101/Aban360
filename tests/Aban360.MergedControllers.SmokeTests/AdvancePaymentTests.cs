using System.Reflection;
using Aban360.Api.Controllers.V1.CalculationPool.Bill.Queries;
using Aban360.CalculationPool.Application.Features.Bill.Services;
using Aban360.CalculationPool.Domain.Features.Bill.Dtos.Queries;
using Aban360.Common.ApplicationUser;
using Aban360.Common.BaseEntities;
using Aban360.Common.Db.Services;
using Aban360.Common.Exceptions;
using Aban360.Common.Extensions;
using Microsoft.AspNetCore.Mvc;
using Xunit;

public sealed class AdvancePaymentTests
{
    private const string BillId = "12345630218";

    [Fact]
    public async Task UsesExistingWaterPaymentIdAndWritesOneOpLog()
    {
        Scenario scenario = new();
        AdvancePaymentOutputDto result = await scenario.Service.GetAsync(new() { BillId = BillId, Amount = 5_000_000 }, scenario.User, default);

        Assert.Equal("علی الحساب", result.Title);
        Assert.Equal(BillId, result.BillId);
        Assert.Equal(TransactionIdGenerator.GeneratePaymentId(5_000_000, BillId, "100"), result.PaymentId);
        Assert.Equal(5_000_000L, result.Amount);
        Assert.Equal("علی احمدی", result.FullName);
        Assert.Equal("علی", result.FirstName);
        Assert.Equal("احمدی", result.Surname);
        Assert.Equal("ناحیه نمونه", result.RegionTitle);
        Assert.Equal("شهر نمونه", result.ZoneTitle);
        Assert.Matches(@"^\d{4}/\d{2}/\d{2}$", result.DateJalali);
        Assert.Matches(@"^\d{2}:\d{2}:\d{2}$", result.Time);
        Assert.Equal(1, scenario.PaymentCalls);
        Assert.Equal(1, scenario.Logs.Count);
        Assert.Equal($"درخواست قبض پیش دریافت بابت شناسه قبض: {BillId} به مبلغ: 5000000 ریال، شناسه پرداخت تولید شده: {result.PaymentId}", scenario.Logs[0]);
    }

    [Theory]
    [InlineData(0L)]
    [InlineData(-1000L)]
    [InlineData(1001L)]
    [InlineData(100_000_000_000L)]
    public async Task InvalidAmountDoesNotGenerateOrLog(long amount)
    {
        Scenario scenario = new();
        await Assert.ThrowsAsync<CustomValidationException>(() => scenario.Service.GetAsync(new() { BillId = BillId, Amount = amount }, scenario.User, default));
        Assert.Equal(0, scenario.PaymentCalls);
        Assert.Empty(scenario.Logs);
    }

    [Fact]
    public async Task AccessDeniedDoesNotLogOrReturnCustomer()
    {
        Scenario scenario = new() { DenyZone = true };
        await Assert.ThrowsAsync<AccessZoneException>(() => scenario.Service.GetAsync(new() { BillId = BillId, Amount = 1000 }, scenario.User, default));
        Assert.Equal(0, scenario.MemberDetailsCalls);
        Assert.Empty(scenario.Logs);
    }

    [Fact]
    public void RouteIsPostUnderPaymentPrefix()
    {
        Type type = typeof(AdvancePaymentController);
        Assert.Equal("v1/payment", type.GetCustomAttribute<RouteAttribute>()!.Template);
        MethodInfo action = type.GetMethod(nameof(AdvancePaymentController.Get))!;
        Assert.NotNull(action.GetCustomAttribute<HttpPostAttribute>());
        Assert.Equal("advance-payment", action.GetCustomAttribute<RouteAttribute>()!.Template);
    }

    private sealed class Scenario
    {
        public IAppUser User { get; } = new TestUser();
        public IAdvancePaymentService Service { get; }
        public int PaymentCalls { get; private set; }
        public int MemberDetailsCalls { get; private set; }
        public bool DenyZone { get; init; }
        public List<string> Logs { get; } = [];

        public Scenario()
        {
            IPaymentIdsService payments = Proxy<IPaymentIdsService>((method, args) =>
            {
                Assert.Equal(nameof(IPaymentIdsService.GeneratePaymentIdGetAsync), method.Name);
                GeneratePaymentIdInputDto input = Assert.IsType<GeneratePaymentIdInputDto>(args[0]);
                Assert.True(input.IsWater);
                Assert.Equal(BillId, input.BillId);
                Assert.Same(User, args[1]);
                PaymentCalls++;
                return Task.FromResult(TransactionIdGenerator.GeneratePaymentId(input.Amount, input.BillId, "100"));
            });
            ICommonMemberQueryService members = Proxy<ICommonMemberQueryService>((method, args) =>
            {
                Assert.Equal(nameof(ICommonMemberQueryService.Get), method.Name);
                if (args[0] is string suppliedBillId)
                {
                    Assert.Equal(BillId, suppliedBillId);
                    return Task.FromResult<ZoneIdAndCustomerNumber?>(new(131302, 123456));
                }
                ZoneIdAndCustomerNumber customer = Assert.IsType<ZoneIdAndCustomerNumber>(args[0]);
                Assert.Equal(131302, customer.ZoneId);
                MemberDetailsCalls++;
                return Task.FromResult<MemberInfoGetDto?>(new()
                {
                    BillId = BillId, ZoneId = 131302, FirstName = " علی ", Surname = "احمدی ",
                    RegionTitle = "ناحیه نمونه", ZoneTitle = "شهر نمونه"
                });
            });
            ICommonZoneService zones = Proxy<ICommonZoneService>((method, args) =>
            {
                Assert.Equal(nameof(ICommonZoneService.IsUserInZone), method.Name);
                Assert.Same(User, args[0]);
                Assert.Equal(131302, args[1]);
                if (DenyZone) throw new AccessZoneException("denied");
                return Task.FromResult<IEnumerable<int>>([131302]);
            });
            IOpLogCommandService log = Proxy<IOpLogCommandService>((method, args) =>
            {
                Assert.Equal(nameof(IOpLogCommandService.Insert), method.Name);
                Assert.Same(User, args[1]);
                Logs.Add(Assert.IsType<string>(args[0]));
                return Task.CompletedTask;
            });
            Type implementation = typeof(IAdvancePaymentService).Assembly.GetTypes().Single(type => type.Name == "AdvancePaymentService");
            Service = (IAdvancePaymentService)Activator.CreateInstance(implementation, payments, members, zones, log)!;
        }

        private static T Proxy<T>(Func<MethodInfo, object?[], object?> callback) where T : class => (T)ScopeDependencyProxy.For(typeof(T), callback);
    }

    private sealed class TestUser : IAppUser
    {
        public Guid UserId { get; } = Guid.NewGuid();
        public string Username => "test";
        public string FullName => "Test User";
        public ICollection<string> Roles => [];
        public bool IsAdmin => false;
    }
}
