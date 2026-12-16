using Aban360.Common.BaseEntities;
using Aban360.ReportPool.Application.Extensions;
using Aban360.ReportPool.Application.Features.BuiltsIns.ServiceLinkTransactions.Handlers.Contracts;
using Aban360.ReportPool.Domain.Features.BuiltIns.ServiceLinkTransaction.Inputs;
using Aban360.ReportPool.Persistence.Extentions;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

internal static class ConnectionCapacityDockerSqlTests
{
    private const string FromDate = "1405/01/01";
    private const string ToDate = "1405/01/30";
    private const long Installed = (long)int.MaxValue + 25;
    private const long Pending = 18;
    private const long Requested = Installed + Pending;

    internal static async Task RunAsync(string database)
    {
        await using SqlConnection connection = new(database);
        await connection.OpenAsync();
        await using (SqlCommand seed = new("""
            CREATE TABLE [Db70].dbo.T46 (C0 int, C2 nvarchar(50));
            CREATE TABLE [Db70].dbo.T51 (C0 int, C1 int, C2 nvarchar(50), StringCode varchar(10));
            CREATE TABLE [Db70].dbo.Village (ZoneId int, VillageId int, VillageName nvarchar(50), StringCode varchar(10));
            CREATE TABLE [Db70].dbo.UsageGroup2 (Id int, Group1Id int, Title nvarchar(50));
            CREATE TABLE [Db70].dbo.UsageGroup3 (Group2Id int, UsageId int);
            INSERT INTO [Db70].dbo.T46 VALUES (1, N'Region');
            INSERT INTO [Db70].dbo.T51 VALUES (101, 1, N'North', '01'), (102, 1, N'South', '02');
            INSERT INTO [Db70].dbo.T51 VALUES (140101, 1, N'Rural North', '03'), (140102, 1, N'Rural South', '04');
            INSERT INTO [Db70].dbo.Village VALUES
                (140101, 1, N'Village A', '031'), (140101, 2, N'Village B', '032'),
                (140102, 1, N'Village C', '041'), (140102, 2, N'Village D', '042');
            INSERT INTO [Db70].dbo.UsageGroup2 VALUES (1, 1, N'Domestic'), (2, 1, N'Commercial');
            INSERT INTO [Db70].dbo.UsageGroup3 VALUES (1, 1), (2, 2);
            CREATE TABLE [CustomerWarehouse].dbo.Clients (
                ZoneId int, CustomerNumber int, RegisterDayJalali varchar(10), LocalId int,
                ReadingNumber varchar(20), BlockCode varchar(10), FirstName nvarchar(30), SureName nvarchar(30),
                Address nvarchar(80), UsageId int, UsageTitle nvarchar(30), WaterDiameterTitle nvarchar(20),
                MainSiphonTitle nvarchar(20), ZoneTitle nvarchar(30), VillageId int,
                DomesticCount int, CommercialCount int, OtherCount int, BillId varchar(20),
                BranchType nvarchar(30), ContractCapacity int NULL, MobileNo varchar(20), PhoneNo varchar(20),
                WaterRequestDate varchar(10), SewageRequestDate varchar(10),
                WaterRegisterDateJalali varchar(10), SewageRegisterDateJalali varchar(10),
                PhysicalWaterInstallDateJalali varchar(10), PhysicalSewageInstallDateJalali varchar(10),
                WaterInstallDate varchar(10), SewageInstallDate varchar(10),
                DeletionStateId int, WaterDiameterId int
            );

            INSERT INTO [CustomerWarehouse].dbo.Clients (
                ZoneId, CustomerNumber, RegisterDayJalali, LocalId, ReadingNumber, UsageId, UsageTitle, ZoneTitle,
                VillageId, DomesticCount, CommercialCount, OtherCount, ContractCapacity, WaterRequestDate,
                SewageRequestDate, WaterRegisterDateJalali, SewageRegisterDateJalali,
                PhysicalWaterInstallDateJalali, PhysicalSewageInstallDateJalali,
                WaterInstallDate, SewageInstallDate, DeletionStateId, WaterDiameterId
            )
            SELECT ZoneId + ZoneOffset, CustomerNumber, SnapshotDate, LocalId, '100', UsageId,
                CASE WHEN UsageId=1 THEN N'Domestic' ELSE N'Commercial' END,
                CASE WHEN ZoneId=101 THEN N'North' ELSE N'South' END,
                VillageId, 1, 0, 0, Capacity, RequestDate, RequestDate,
                InstallDate, InstallDate, InstallDate, InstallDate, InstallDate, InstallDate, Deleted, 1
            FROM (VALUES
                (101, 1, '1405/01/02', 1, 1, 1, 500,        '1405/01/01', '1405/01/04', 0),
                (101, 1, '1405/01/05', 2, 1, 1, 2147483647, '1405/01/01', '1405/01/04', 0),
                (102, 2, '1405/01/06', 3, 2, 2, 25,         '1405/01/01', '1405/01/05', 0),
                (102, 3, '1405/01/07', 4, 1, 1, NULL,       '1405/01/01', '1405/01/06', 0),
                (101, 4, '1405/01/08', 5, 2, 2, 7,          '1405/01/01', '0000/00/00', 0),
                (102, 5, '1405/01/09', 6, 1, 1, 11,         '1405/01/01', '0000/00/00', 0),
                (101, 6, '1405/01/10', 7, 1, 1, 100,        '1405/01/01', '1405/01/04', 1),
                (101, 7, '1405/02/01', 8, 1, 1, 100,        '1405/01/01', '1405/01/04', 0)
            ) AS v(ZoneId, CustomerNumber, SnapshotDate, LocalId, UsageId, VillageId, Capacity, RequestDate, InstallDate, Deleted)
            CROSS JOIN (VALUES (0), (140000)) AS area(ZoneOffset);
            """, connection))
        {
            await seed.ExecuteNonQueryAsync();
        }

        try
        {
            ServiceCollection services = new();
            services.AddSingleton<IConfiguration>(new ConfigurationBuilder().AddInMemoryCollection(
                new Dictionary<string, string?> { ["ConnectionStrings:ReportConnection"] = database }).Build());
            services.AddReportPoolApplicationInjections();
            services.AddReportPoolPersistenceInjections();
            await using ServiceProvider provider = services.BuildServiceProvider(validateScopes: true);
            await using AsyncServiceScope scope = provider.CreateAsyncScope();
            foreach (bool isWater in new[] { true, false })
                await CheckReportsAsync(scope.ServiceProvider, isWater);

            Console.WriteLine("PASS: all 21 connection capacity report modes, for water and sewage, including nulls, snapshots, large sums and village grouping.");
        }
        finally
        {
            await using SqlCommand cleanup = new("""
                DROP TABLE [CustomerWarehouse].dbo.Clients;
                DROP TABLE [Db70].dbo.UsageGroup3;
                DROP TABLE [Db70].dbo.UsageGroup2;
                DROP TABLE [Db70].dbo.Village;
                DROP TABLE [Db70].dbo.T51;
                DROP TABLE [Db70].dbo.T46;
                """, connection);
            await cleanup.ExecuteNonQueryAsync();
        }
    }

    private static async Task CheckReportsAsync(IServiceProvider sp, bool isWater)
    {
        CancellationToken ct = CancellationToken.None;
        SewageWaterRequestInputDto request = new() { IsWater = isWater, FromDateJalali = FromDate, ToDateJalali = ToDate, ZoneIds = [101, 102], UsageIds = [1, 2] };
        SewageWaterInstallationInputDto install = new() { IsWater = isWater, FromDateJalali = FromDate, ToDateJalali = ToDate, ZoneIds = [101, 102], UsageIds = [1, 2] };
        SewageWaterRequestNonInstalledInputDto pending = new() { IsWater = isWater, FromDateJalali = FromDate, ToDateJalali = ToDate, ZoneIds = [101, 102], UsageIds = [1, 2] };
        SewageWaterRequestByUsageGroupInputDto requestGroup = new() { IsWater = isWater, FromDateJalali = FromDate, ToDateJalali = ToDate, ZoneIds = [101, 102], UsageGroupId = 1 };
        SewageWaterInstallationByUsageGroupInputDto installGroup = new() { IsWater = isWater, FromDateJalali = FromDate, ToDateJalali = ToDate, ZoneIds = [101, 102], UsageGroupId = 1 };
        SewageWaterRequestWithStringCodeInputDto code = new() { IsWater = isWater, IsZone = true, FromDateJalali = FromDate, ToDateJalali = ToDate, ZoneIds = [101, 102], UsageIds = [1, 2] };

        Check(await sp.GetRequiredService<ISewageWaterRequestDetailHandler>().Handle(request, ct), Requested, 5);
        Check(await sp.GetRequiredService<ISewageWaterRequestSummaryHandler>().Handle(request, ct), Requested, 2);
        Check(await sp.GetRequiredService<ISewageWaterRequestSummaryByUsageGroupHandler>().Handle(requestGroup, ct), Requested, 2);
        Check(await sp.GetRequiredService<ISewageWaterRequestSummaryByZoneHandler>().Handle(request, ct), Requested, 2);
        Check(await sp.GetRequiredService<ISewageWaterRequestSummaryByZoneAndUsageHandler>().Handle(request, ct), Requested, 4);
        Check(await sp.GetRequiredService<ISewageWaterRequestSummaryByZoneGroupingHandler>().HandleFlat(request, ct), Requested, 2, grouped: true);
        Check(await sp.GetRequiredService<ISewageWaterRequestSummaryByZoneWithStringCodeHandler>().Handle(code, ct), Requested, 2);
        Check(await sp.GetRequiredService<ISewageWaterRequestSummaryByZoneWithStringCodeHandler>().Handle(code with { IsZone = false, ZoneIds = [140101, 140102] }, ct), Requested, 4);

        Check(await sp.GetRequiredService<ISewageWaterInstallationDetailHandler>().Handle(install, ct), Installed, 3);
        Check(await sp.GetRequiredService<ISewageWaterInstallationSummaryHandler>().Handle(install, ct), Installed, 2);
        Check(await sp.GetRequiredService<ISewageWaterInstallationSummaryByUsageGroupHandler>().Handle(installGroup, ct), Installed, 2);
        Check(await sp.GetRequiredService<ISewageWaterInstallationSummaryByZoneIdHandler>().Handle(install, ct), Installed, 2);
        Check(await sp.GetRequiredService<ISewageWaterInstallationSummaryByZoneAndUsageHandler>().Handle(install, ct), Installed, 3);
        Check(await sp.GetRequiredService<ISewageWaterInstallationSummaryByZoneIdGroupingHandler>().HandleFlat(install, ct), Installed, 2, grouped: true);

        Check(await sp.GetRequiredService<ISewageWaterInstallationDepartmentDetailHandler>().Handle(install, ct), Installed, 3);
        Check(await sp.GetRequiredService<ISewageWaterInstallationDepartmentSummaryHandler>().Handle(install, ct), Installed, 2);
        Check(await sp.GetRequiredService<ISewageWaterInstallationDepartmentSummaryByZoneHandler>().Handle(install, ct), Installed, 2);
        Check(await sp.GetRequiredService<ISewageWaterInstallationDepartmentSummaryByZoneIdGroupingHandler>().HandleFlat(install, ct), Installed, 2, grouped: true);

        Check(await sp.GetRequiredService<ISewageWaterRequestNonInstalledDetailHandler>().Handle(pending, ct), Pending, 2);
        Check(await sp.GetRequiredService<ISewageWaterRequestNonInstalledSummaryHandler>().Handle(pending, ct), Pending, 2);
        Check(await sp.GetRequiredService<ISewageWaterRequestNonInstalledSummaryByZoneHandler>().Handle(pending, ct), Pending, 2);
        Check(await sp.GetRequiredService<ISewageWaterRequestNonInstalledSummaryByZoneGroupedHandler>().HandleFlat(pending, ct), Pending, 2, grouped: true);

        // Verify empty reports do not retain a previous total.
        Check(await sp.GetRequiredService<ISewageWaterRequestDetailHandler>().Handle(request with { ZoneIds = [999] }, ct), 0, 0);
        Check(await sp.GetRequiredService<ISewageWaterInstallationSummaryByZoneIdHandler>().Handle(install with { ZoneIds = [999] }, ct), 0, 0);
    }

    private static void Check<THeader, TRow>(ReportOutput<THeader, TRow> result, long expected, int rowCount, bool grouped = false)
    {
        long Read(object row, string column) => Convert.ToInt64(row.GetType().GetProperty(column)!.GetValue(row));
        string headerColumn = typeof(THeader).GetProperty("SumContractualCapacity") is null ? "ContractualCapacity" : "SumContractualCapacity";
        Assert.Equal(expected, Read(result.ReportHeader!, headerColumn));
        TRow[] rows = result.ReportData.ToArray();
        if (grouped)
        {
            TRow group = Assert.Single(rows, r => (bool)typeof(TRow).GetProperty("IsFirstRow")!.GetValue(r)!);
            Assert.Equal(expected, Read(group!, "ContractualCapacity"));
            rows = rows.Where(r => !(bool)typeof(TRow).GetProperty("IsFirstRow")!.GetValue(r)!).ToArray();
        }
        Assert.Equal(rowCount, rows.Length);
        Assert.Equal(expected, rows.Sum(r => Read(r!, "ContractualCapacity")));
    }
}
