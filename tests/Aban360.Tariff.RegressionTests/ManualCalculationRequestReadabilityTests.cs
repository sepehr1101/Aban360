using System.Reflection;
using Aban360.ClaimPool.Application.Features.Request.Services;
using Aban360.ClaimPool.Application.Features.Request.Validations;
using Aban360.ClaimPool.Domain.Constants;
using Aban360.ClaimPool.Domain.Features.Request.Dto.Commands;
using Aban360.ClaimPool.Domain.Features.Request.Dto.Queries;
using Aban360.ClaimPool.Persistence.Features.Land.Queries.Contracts;
using Aban360.ClaimPool.Persistence.Features.Request.Queries.Contracts;
using Aban360.Common.ApplicationUser;
using Aban360.Common.BaseEntities;
using Aban360.Common.Exceptions;
using Aban360.ReportPool.Domain.Base;
using DNTPersianUtils.Core;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Configuration;
using Xunit;

public sealed class ManualCalculationRequestReadabilityTests
{
    [Theory]
    [InlineData("track")]
    [InlineData("item")]
    [InlineData("amount")]
    [InlineData("category")]
    public async Task InvalidInsertStopsBeforeQueries(string invalidField)
    {
        Fixture fixture = new();
        KartInsertManualInputDto input = ValidInput(1000, KartCategoryTypeEnum.Debtor);
        switch (invalidField)
        {
            case "track": input.TrackNumber = 0; break;
            case "item": input.AmountItemId = 0; break;
            case "amount": input.Amount = 0; break;
            case "category": input.CategoryType = 0; break;
        }
        await Assert.ThrowsAsync<CustomValidationException>(() => fixture.Service.InsertAsync(input, fixture.User, CancellationToken.None));
        Assert.Empty(fixture.Calls);
    }

    [Theory]
    [InlineData(0, 25)]
    [InlineData(12345, 0)]
    public async Task InvalidRemovalStopsBeforeQueries(int trackNumber, int id)
    {
        Fixture fixture = new();
        await Assert.ThrowsAsync<CustomValidationException>(() => fixture.Service.RemoveAsync(new() { TrackNumber = trackNumber, Id = id }, CancellationToken.None));
        Assert.Empty(fixture.Calls);
    }

    [Theory]
    [InlineData(KartCategoryTypeEnum.Debtor, 3_000_000_000L)]
    [InlineData(KartCategoryTypeEnum.Debtor, -1000L)]
    [InlineData(KartCategoryTypeEnum.Creditor, 1000L)]
    [InlineData(KartCategoryTypeEnum.Creditor, -1000L)]
    public async Task InsertionPreservesQueryOrderAndManualKartFields(KartCategoryTypeEnum category, long amount)
    {
        Fixture fixture = new();
        KartInsertManualInputDto input = ValidInput(amount, category);
        DateTime before = DateTime.Now;
        // No real connection string is configured; valid inputs must reach the SQL boundary.
        await Assert.ThrowsAsync<ArgumentIsNullException>(() => fixture.Service.InsertAsync(input, fixture.User, CancellationToken.None));
        Assert.Equal(new[] { "tracking", "moshtrak", "offering", "discount" }, fixture.Calls);

        MethodInfo mapper = fixture.Service.GetType().GetMethods(BindingFlags.Instance | BindingFlags.NonPublic)
            .Single(method => method.ReturnType == typeof(KartInsertDto));
        KartInsertDto actual = (KartInsertDto)mapper.Invoke(fixture.Service, [input, fixture.Moshtrak])!;
        DateTime after = DateTime.Now;
        Assert.Contains(actual.CurrentDateJalali, new[] { before.ToShortPersianDateString(), after.ToShortPersianDateString() });
        Assert.Contains(actual.DueDateJalali, new[] { before.AddMonths(1).ToShortPersianDateString(), after.AddMonths(1).ToShortPersianDateString() });
        KartInsertDto expected = new()
        {
            ZoneId = 131420, CustomerNumber = 321, ReadingNumber = "012345", StringTrackNumber = "00000012345",
            Serial = 10000, Barge = 0, CurrentDateJalali = actual.CurrentDateJalali, DueDateJalali = actual.DueDateJalali,
            DiscountTypeId = 0, FinalAmount = amount, Amount = amount, DiscountAmount = 0, PardN = amount, PardG = 0,
            Sum = amount, AmountItemId = 301, SiphonId = 125, UsageId = 3, IsRegister = false, TotalServicesAmount = amount,
            FirstInstallment = amount, JGEST_FA = 0, PishFa = 0, InstallmentPercent = 100, Operator = 666,
            DomesticUnit = 5, CommercialUnit = 6, OtherUnit = 7, KartTypeId = 8, InsertedBy = ReportLiterals.RayabPersian,
            BankDateJalali = string.Empty, Installment = 0, InstallmentCount = 1, MeterDiameterId = 3, Ser = 0, Type = (int)category
        };
        Assert.Equal(expected, actual);
    }

    [Fact]
    public async Task RemovalReachesTransactionWithoutSeparateKartLookup()
    {
        Fixture fixture = new();
        await Assert.ThrowsAsync<ArgumentIsNullException>(() => fixture.Service.RemoveAsync(new() { TrackNumber = 12345, Id = 25 }, CancellationToken.None));
        Assert.Equal(new[] { "tracking" }, fixture.Calls);
    }

    [Theory]
    [InlineData(TrackingStatusEnum.AmountIsConfirmed)]
    [InlineData(TrackingStatusEnum.Registered)]
    [InlineData(TrackingStatusEnum.Deleted)]
    public async Task ConfirmedOrTerminalRequestsRejectManualEdits(TrackingStatusEnum status)
    {
        Fixture fixture = new(status);
        await Assert.ThrowsAsync<InvalidTrackingException>(() => fixture.Service.InsertAsync(ValidInput(100, KartCategoryTypeEnum.Debtor), fixture.User, CancellationToken.None));
        await Assert.ThrowsAsync<InvalidTrackingException>(() => fixture.Service.RemoveAsync(new() { TrackNumber = 12345, Id = 25 }, CancellationToken.None));
        Assert.Equal(new[] { "tracking", "tracking" }, fixture.Calls);
    }

    private static KartInsertManualInputDto ValidInput(long amount, KartCategoryTypeEnum category) => new()
    {
        TrackNumber = 12345, AmountItemId = 301, Amount = amount, CategoryType = category
    };

    private sealed class Fixture
    {
        public readonly List<string> Calls = new();
        public readonly MoshtrakOutputDto Moshtrak = new()
        {
            ZoneId = 131420, CustomerNumber = 321, ReadingNumber = "012345", TrackNumber = 12345,
            MainSiphon = 125, UsageId = 3, DomesticUnit = 5, CommercialUnit = 6, OtherUnit = 7, MeterDiameterId = 3
        };
        public IManualCalculationRequestService Service { get; }
        public IAppUser User { get; } = Proxy<IAppUser>((method, _) => throw new InvalidOperationException(method.Name));

        public Fixture(TrackingStatusEnum status = TrackingStatusEnum.CalculationConfirmed)
        {
            Type serviceType = typeof(IManualCalculationRequestService).Assembly.GetType("Aban360.ClaimPool.Application.Features.Request.Services.ManualCalculationRequestService")!;
            Service = (IManualCalculationRequestService)Activator.CreateInstance(serviceType,
                new HttpContextAccessor(),
                Proxy<ITrackingQueryService>((method, args) =>
                {
                    Assert.Equal("GetLatest", method.Name);
                    Assert.Equal(12345, args[0]);
                    Calls.Add("tracking");
                    return Task.FromResult(new TrackingOutputDto { ZoneId = 131420, StatusId = (int)status, TrackNumber = 12345, StringTrackNumber = "00000012345" });
                }),
                Proxy<IMoshtrakQueryService>((method, args) =>
                {
                    Assert.Equal("Get", method.Name);
                    Assert.Equal(MoshtrakSearchTypeEnum.ByTrackNumber, args[1]);
                    Calls.Add("moshtrak");
                    return Task.FromResult<IEnumerable<MoshtrakOutputDto>>([Moshtrak]);
                }),
                Proxy<IT100QueryService>((method, args) =>
                {
                    Assert.Equal(301, args[0]); Assert.Equal(true, args[1]);
                    Calls.Add("offering");
                    return Task.FromResult(new NumericDictionary(301, "offering"));
                }),
                Proxy<IT15QueryService>((method, args) =>
                {
                    Assert.Equal(0, args[0]); Assert.Equal(false, args[1]);
                    Calls.Add("discount");
                    return Task.FromResult(new NumericDictionary(0, "no discount"));
                }),
                new KartInsertManualValidator(), new ConfigurationBuilder().Build(),
                new KartRemoveManualValidator())!;
        }
    }

    private static T Proxy<T>(Func<MethodInfo, object?[], object> call) where T : class
    {
        T instance = DispatchProxy.Create<T, AfterSaleQueryProxy>();
        ((AfterSaleQueryProxy)(object)instance).Call = call;
        return instance;
    }
}
