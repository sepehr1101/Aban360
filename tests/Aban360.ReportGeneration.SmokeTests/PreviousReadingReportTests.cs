using Aban360.Common.ApplicationUser;
using Aban360.Common.BaseEntities;
using Aban360.Common.Db.Extensions;
using Aban360.Common.Db.Services;
using Aban360.Common.Db.Services.Dtos;
using Aban360.ReportPool.Application.Extensions;
using Aban360.ReportPool.Application.Features.WaterInvoice.Handler.Contracts;
using Aban360.ReportPool.Domain.Features.InvoiceInfo.Dto;
using Aban360.ReportPool.Persistence.Extentions;
using Aban360.ReportPool.Persistence.Features.ConsumersInfo.Contracts;
using Aban360.ReportPool.Persistence.Features.WaterInvoice.Contracts;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

public sealed class PreviousReadingReportTests
{
    private const int ZoneId = 131420;
    private const int CustomerNumber = 123;
    private const string BillId = "1234567890123";
    private const string InstallationDate = "1401/01/02";
    private const string PreviousDate = "1405/07/15";

    [Fact]
    public void WaterInvoiceHandlersResolveWithoutOldCalcPoolRegistration()
    {
        ServiceCollection services = new();
        services.AddSingleton<IConfiguration>(new ConfigurationBuilder().Build());
        services.AddCommonDbInjections();
        services.AddReportPoolApplicationInjections();
        services.AddReportPoolPersistenceInjections();
        using ServiceProvider provider = services.BuildServiceProvider(validateScopes: true);
        using IServiceScope scope = provider.CreateScope();

        Assert.NotNull(scope.ServiceProvider.GetRequiredService<IBillTransactionDetailsGetHandler>());
        Assert.NotNull(scope.ServiceProvider.GetRequiredService<IBillLatestListGetHandler>());
        Assert.DoesNotContain(typeof(IBillLatestListGetHandler).Assembly.GetReferencedAssemblies(),
            reference => reference.Name == "Aban360.OldCalcPool");
    }

    [Theory]
    [InlineData(650, PreviousDate, 650, PreviousDate)]
    [InlineData(0, InstallationDate, 0, InstallationDate)]
    [InlineData(null, null, 0, InstallationDate)]
    public async Task TransactionReportUsesPreviousReadingOrItsOwnFallback(
        int? number, string? date, int expectedNumber, string expectedDate)
    {
        Fixture fixture = new(number, date);
        using ServiceProvider provider = fixture.CreateProvider();
        using IServiceScope scope = provider.CreateScope();
        IBillTransactionDetailsGetHandler handler = scope.ServiceProvider.GetRequiredService<IBillTransactionDetailsGetHandler>();

        ReportOutput<BillTransactionDetailHeaderOutputDto, BillTransactionDetailDataOutputDto> result =
            await handler.Handle(BillId, new AppUserManual(), CancellationToken.None);

        Assert.Equal(expectedNumber, result.ReportHeader.PreviousMeterNumber);
        Assert.Equal(expectedDate, result.ReportHeader.PreviousMeterDateJalali);
        Assert.Equal(1, fixture.ReadingLookups);
    }

    [Theory]
    [InlineData(false, false, 650, PreviousDate, 650, PreviousDate, 1)]
    [InlineData(false, false, 0, InstallationDate, 0, InstallationDate, 1)]
    [InlineData(false, false, null, null, 1, InstallationDate, 1)]
    [InlineData(true, true, 650, PreviousDate, 650, PreviousDate, 1)]
    [InlineData(true, true, 0, InstallationDate, 0, InstallationDate, 1)]
    [InlineData(true, true, null, null, 1, InstallationDate, 1)]
    [InlineData(true, false, 650, PreviousDate, 500, "1405/05/10", 0)]
    public async Task LatestBillsRespectTheSourceAndReturnedStatus(bool useBedBes, bool isReturned,
        int? number, string? date, int expectedNumber, string expectedDate, int expectedLookups)
    {
        Fixture fixture = new(number, date) { IsReturned = isReturned };
        using ServiceProvider provider = fixture.CreateProvider();
        using IServiceScope scope = provider.CreateScope();
        IBillLatestListGetHandler handler = scope.ServiceProvider.GetRequiredService<IBillLatestListGetHandler>();
        BillLatestListInputDto input = new(ZoneId, "100", "200");
        AppUserManual user = new();

        ReportOutput<BillLatestListHeaderOutputDto, BillLatestListDataOutputDto> result = useBedBes
            ? await handler.HandleByBedBes(input, user, CancellationToken.None)
            : await handler.Handle(input, user, CancellationToken.None);

        BillLatestListDataOutputDto row = Assert.Single(result.ReportData);
        Assert.Equal(expectedNumber, row.PreviousNumber);
        Assert.Equal(expectedDate, row.PreviousDateJalali);
        Assert.Equal(expectedLookups, fixture.ReadingLookups);
    }

    private sealed class Fixture(int? number, string? date)
    {
        private readonly ZoneIdAndCustomerNumber _customer = new(ZoneId, CustomerNumber);
        public int ReadingLookups { get; private set; }
        public bool IsReturned { get; init; }

        public ServiceProvider CreateProvider()
        {
            ServiceCollection services = new();
            services.AddReportPoolApplicationInjections();
            services.AddSingleton(Proxy.For<IBillQueryService>((method, _) => method.Name switch
            {
                nameof(IBillQueryService.GetBillDetails) => Task.FromResult<IEnumerable<BillTransactionDetailGetDto>>([]),
                nameof(IBillQueryService.GetLatestList) or nameof(IBillQueryService.GetLatestListByBedBes) =>
                    Task.FromResult<IEnumerable<BillLatestListDataOutputDto>>([new()
                    {
                        BillId = BillId, ZoneId = ZoneId, CustomerNumber = CustomerNumber,
                        IsReturned = IsReturned, PreviousNumber = 500, PreviousDateJalali = "1405/05/10"
                    }]),
                _ => throw new InvalidOperationException(method.Name)
            }));
            services.AddSingleton(Proxy.For<ICommonMemberQueryService>((method, args) => args[0] switch
            {
                string billId when billId == BillId => Task.FromResult<ZoneIdAndCustomerNumber?>(_customer),
                ZoneIdAndCustomerNumber customer when customer == _customer => Task.FromResult<MemberInfoGetDto?>(new()
                {
                    BillId = BillId, ZoneId = ZoneId, CustomerNumber = CustomerNumber, MeterInstallationDateJalali = InstallationDate
                }),
                _ => throw new InvalidOperationException(method.Name)
            }));
            services.AddSingleton(Proxy.For<ICommonZoneService>((_, args) =>
            {
                Assert.Equal(ZoneId, args[1]);
                return Task.FromResult<IEnumerable<int>>([ZoneId]);
            }));
            services.AddSingleton(Proxy.For<ILatestWaterMeterInfoQueryService>((_, _) => Task.FromResult<string?>(null)));
            services.AddSingleton(Proxy.For<IPreviousMeterReadingQueryService>((method, args) =>
            {
                Assert.Equal(nameof(IPreviousMeterReadingQueryService.GetPreviousDateAndNumber), method.Name);
                Assert.Equal(_customer, Assert.Single(args));
                ReadingLookups++;
                return Task.FromResult<PreviousMeterReadingDto?>(number.HasValue
                    ? new() { PreviousNumber = number.Value, PreviousDateJalali = date! }
                    : null);
            }));
            return services.BuildServiceProvider(validateScopes: true);
        }
    }
}
