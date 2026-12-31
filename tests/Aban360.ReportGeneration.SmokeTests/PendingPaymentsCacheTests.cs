using System.IO.Compression;
using System.Security.Claims;
using Aban360.Api.Controllers.V1.ReportPool.BuiltIns.PaymentsTransactions;
using Aban360.Common.BaseEntities;
using Aban360.Common.Caching;
using Aban360.Common.Exceptions;
using Aban360.Common.Extensions;
using Aban360.ReportPool.Application.Extensions;
using Aban360.ReportPool.Application.Features.BuiltsIns.PaymentTransacionts.Handlers.Contracts;
using Aban360.ReportPool.Domain.Features.BuiltIns.PaymentsTransactions.Inputs;
using Aban360.ReportPool.Domain.Features.BuiltIns.PaymentsTransactions.Outputs;
using Aban360.ReportPool.Persistence.Features.BuiltIns.PaymentTransactions.Contracts;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

public sealed partial class ExistingScenariosTests
{
    [Fact]
    public async Task PendingPaymentsExcelUsesReportCache()
    {
        PendingPaymentsQueryProbe query = new();
        using Pipeline pipeline = new(PendingPaymentsServices(query));
        string originalPath = ExcelManagement.pathBase;
        DirectoryInfo output = Directory.CreateTempSubdirectory("aban360-pending-payments-");
        ExcelManagement.pathBase = output.FullName;
        try
        {
            async Task<(Guid Id, string Path)> Generate(int zone, string connectionId, int expectedCalls)
            {
                using IServiceScope scope = pipeline.CreateScope();
                IPendingPaymentsPrintsHandler handler = scope.ServiceProvider.GetRequiredService<IPendingPaymentsPrintsHandler>();
                ReportCachePolicy policy = scope.ServiceProvider.GetRequiredService<ReportCachePolicy>();
                Assert.Equal(TimeSpan.FromMinutes(10), policy.GetExpiration(handler.GetType()));
                ClaimsIdentity identity = new([new Claim(ClaimTypes.UserData, Guid.NewGuid().ToString())], "test");
                PendingPaymentsPrintsController controller = new(handler, pipeline.Generator)
                {
                    ControllerContext = new() { HttpContext = new DefaultHttpContext { User = new ClaimsPrincipal(identity) } }
                };
                int callsBeforeQueue = query.Calls;
                Assert.IsType<OkObjectResult>(await controller.GetExcel(connectionId, PendingPaymentsInput(zone), default));
                Assert.Equal(callsBeforeQueue, query.Calls);
                await pipeline.Execute();
                Assert.Equal(expectedCalls, query.Calls);
                Assert.Equal(connectionId, pipeline.Record.ConnectionId);
                Assert.Equal(pipeline.Record.Id, pipeline.Notifications.Last().ReportId);
                string path = Assert.IsType<string>(pipeline.Record.ReportPath);
                Assert.True(File.Exists(path));
                return (pipeline.Record.Id, path);
            }

            (Guid firstId, string firstPath) = await Generate(101, "first", 1);
            (Guid secondId, string secondPath) = await Generate(101, "second", 1);
            Assert.NotEqual(firstId, secondId);
            Assert.NotEqual(firstPath, secondPath);
            using (ZipArchive workbook = ZipFile.OpenRead(secondPath))
                Assert.NotNull(workbook.GetEntry("xl/workbook.xml"));
            await Generate(102, "different-zone", 2);
        }
        finally
        {
            ExcelManagement.pathBase = originalPath;
            foreach (FileInfo file in output.EnumerateFiles("*.xlsx"))
                file.Delete();
            output.Delete();
        }
    }

    [Fact]
    public async Task PendingPaymentsCacheValidatesAndIsolatesResults()
    {
        PendingPaymentsQueryProbe query = new() { HasRows = false };
        using ServiceProvider provider = PendingPaymentsServices(query).BuildServiceProvider();
        using IServiceScope scope = provider.CreateScope();
        IPendingPaymentsPrintsHandler handler = scope.ServiceProvider.GetRequiredService<IPendingPaymentsPrintsHandler>();

        await Assert.ThrowsAsync<InvalidTrackingException>(() => handler.Handle(PendingPaymentsInput(101), default));
        query.HasRows = true;
        ReportOutput<PendingPaymentsPrintstHeaderOutputDto, PendingPaymentPrintsDataOutputDto> first =
            await handler.Handle(PendingPaymentsInput(101), default);
        first.ReportHeader.RecordCount = 123;
        Assert.Single(first.ReportData).DebtAmount = 999;
        ReportOutput<PendingPaymentsPrintstHeaderOutputDto, PendingPaymentPrintsDataOutputDto> second =
            await handler.Handle(PendingPaymentsInput(101), default);
        Assert.Equal(1, second.ReportHeader.RecordCount);
        Assert.Equal(25000L, Assert.Single(second.ReportData).DebtAmount);
        Assert.Equal(2, query.Calls);

        PendingPaymentsInputDto invalid = PendingPaymentsInput(101);
        invalid.ZoneIds = [];
        await Assert.ThrowsAsync<CustomValidationException>(() => handler.Handle(invalid, default));
        Assert.Equal(2, query.Calls);

        PendingPaymentsInputDto filtered = PendingPaymentsInput(101);
        filtered.UsageConsumptionIds = [4];
        await handler.Handle(filtered, default);
        Assert.Equal(3, query.Calls);
    }

    private static ServiceCollection PendingPaymentsServices(PendingPaymentsQueryProbe query)
    {
        ServiceCollection services = new();
        services.AddReportPoolApplicationInjections();
        services.AddSingleton<IPendingPaymentsQueryService>(Proxy.For<IPendingPaymentsQueryService>((method, _) =>
        {
            Assert.Equal(nameof(IPendingPaymentsQueryService.GetInfo), method.Name);
            query.Calls++;
            PendingPaymentsDataOutputDto[] rows = query.HasRows
                ? [new() { BillId = "1234567890123", EndingDebt = 25000, DebtPeriodCount = 2, FirstName = "Test", Surname = "Customer" }]
                : [];
            return Task.FromResult(new ReportOutput<PendingPaymentsHeaderOutputDto, PendingPaymentsDataOutputDto>("test", new(), rows));
        }));
        return services;
    }

    private static PendingPaymentsInputDto PendingPaymentsInput(int zone) => new()
    {
        FromDateJalali = "1402/01/01",
        ToDateJalali = "1402/01/02",
        ZoneIds = [zone]
    };

    private sealed class PendingPaymentsQueryProbe
    {
        public int Calls { get; set; }
        public bool HasRows { get; set; } = true;
    }
}
