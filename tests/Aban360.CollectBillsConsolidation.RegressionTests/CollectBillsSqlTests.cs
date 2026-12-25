using Aban360.Common.Exceptions;
using DNTPersianUtils.Core;
using Aban360.CalculationPool.Domain.Features.Bill.Dtos.Commands;
using Aban360.CalculationPool.Domain.Features.CollectBills.Inputs;
using Aban360.CalculationPool.Persistence.Features.Bill.Commands.Implementations;
using Aban360.CalculationPool.Persistence.Features.Bill.Queries.Implementations;
using Dapper;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.Configuration;
using Xunit;

public sealed class CollectBillsSqlTests
{
    [Fact]
    public void SqlClientRuntimeIsAvailableWithoutDocker()
    {
        // Construct both types to detect an accidental reference to the unsupported facade.
        // No connection is opened and no database or Docker access is required.
        SqlConnectionStringBuilder builder = new("Server=127.0.0.1,1433;Database=master;Integrated Security=True;");
        using SqlConnection connection = new(builder.ConnectionString);
        Assert.Equal("127.0.0.1,1433", connection.DataSource);
        Assert.Equal(System.Data.ConnectionState.Closed, connection.State);
    }

    [CollectBillsDockerFact]
    public async Task RealSqlClaimsAreAtomicAndAuditFileIsVisible()
    {
        string? cs = Environment.GetEnvironmentVariable("ABAN360_COLLECTBILLS_TEST_SQL");
        Assert.False(string.IsNullOrEmpty(cs));
        SqlConnectionStringBuilder builder = new(cs);
        Assert.StartsWith("127.0.0.1,", builder.DataSource);
        Assert.Equal("master", builder.InitialCatalog);
        using SqlConnection connection = new(cs);
        await connection.OpenAsync();
        Assert.Null(await connection.ExecuteScalarAsync<int?>("SELECT DB_ID('Atlas')"));
        await connection.ExecuteAsync("CREATE DATABASE Atlas");
        await connection.ExecuteAsync("""
            CREATE TABLE Atlas.dbo.CollectBillsDetail(
                Id int IDENTITY PRIMARY KEY, GroupingId uniqueidentifier NOT NULL,
                StepId int NOT NULL, InsertDateTime datetime2 NOT NULL,
                FinishDateTime datetime2 NULL, FileName nvarchar(255) NULL, Description nvarchar(max) NULL);
            CREATE TABLE Atlas.dbo.CollectBillsStep(Id int PRIMARY KEY, Title nvarchar(50), [Order] int);
            INSERT Atlas.dbo.CollectBillsStep VALUES (1,N'Initialize',1),(2,N'CreateZip',2),(3,N'Upload',3);
            """);
        IConfiguration config = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?> { ["ConnectionStrings:ReportConnection"] = cs }).Build();
        CollectBillsStepStore store = new(config);
        Guid group = Guid.NewGuid();
        DateTime time = DateTime.Now;
        CollectBillsDetailInsertDto step = new(group, 1, time, null, "initial");
        Task<int>[] claims = Enumerable.Range(0, 8).Select(async _ =>
        {
            try { return await store.StartAsync(step); }
            catch (IdempotentOperationInProgressException) { return 0; }
        }).ToArray();
        int id = Assert.Single(await Task.WhenAll(claims), x => x > 0);
        await store.FinishAsync(new(id, null, "initialized", time));
        int zip = await store.StartAsync(new(group, 2, time, null, ""));
        await store.FinishAsync(new(zip, "test.zip", "created", time));
        // Upload must claim the same ZIP produced by the previous step.
        await Assert.ThrowsAsync<IdempotentOperationInProgressException>(() =>
            store.StartAsync(new(group, 3, time, null, "")));
        int upload = await store.StartAsync(new(group, 3, time, null, "") { FileName = "test.zip" });
        await store.FinishAsync(new(upload, "test.zip", "failed", time));
        Assert.Equal(3, await connection.ExecuteScalarAsync<int>("SELECT COUNT(*) FROM Atlas.dbo.CollectBillsDetail"));
        string jalali = time.ToShortPersianDateString();
        CollectBillsDetailQueryService query = new(config);
        var report = Assert.Single(await query.Get(new CollectBillsDetialReportInputDto { FromDateJalali = jalali, ToDateJalali = jalali }));
        Assert.Equal(id, report.FirstId);
        Assert.Equal(upload, report.LastId);
        Assert.Equal("test.zip", report.FileName);
        Assert.Equal("failed", report.LastStepDescription);
        await Assert.ThrowsAsync<IdempotentOperationInProgressException>(() => store.StartAsync(new(group, 3, time, null, "retry")));
        Guid retryGroup = Guid.NewGuid();
        int init1 = await store.StartAsync(new(retryGroup, 1, time, null, "initial"));
        await store.FinishAsync(new(init1, null, CollectBillsStepClaimPolicy.RetryMarker + " queue failed", time));
        int init2 = await store.StartAsync(new(retryGroup, 1, time, null, "retry"));
        Assert.NotEqual(init1, init2);
        await Assert.ThrowsAsync<IdempotentOperationInProgressException>(() => store.StartAsync(new(retryGroup, 1, time, null, "concurrent")));
        await store.FinishAsync(new(init2, null, "queued", time));
        int zip1 = await store.StartAsync(new(retryGroup, 2, time, null, ""));
        await store.FinishAsync(new(zip1, "old.zip", CollectBillsStepClaimPolicy.RetryMarker + " queue failed", time));
        await Assert.ThrowsAsync<IdempotentOperationInProgressException>(() => store.StartAsync(new(retryGroup, 3, time, null, "") { FileName = "old.zip" }));
        int init3 = await store.StartAsync(new(retryGroup, 1, time, null, "retry"));
        await store.FinishAsync(new(init3, null, "queued", time));
        int zip2 = await store.StartAsync(new(retryGroup, 2, time, null, ""));
        await store.FinishAsync(new(zip2, "new.zip", "created", time));
        await Assert.ThrowsAsync<IdempotentOperationInProgressException>(() => store.StartAsync(new(retryGroup, 3, time, null, "") { FileName = "old.zip" }));
        await store.StartAsync(new(retryGroup, 3, time, null, "") { FileName = "new.zip" });
        await Assert.ThrowsAsync<IdempotentOperationInProgressException>(() => store.StartAsync(new(retryGroup, 1, time, null, "retry")));
        await CheckExportQuery(connection, config);
    }
    private static async Task CheckExportQuery(SqlConnection connection, IConfiguration config)
    {
        foreach (string db in new[] { "CustomerWarehouse", "Db70", "CounterReadingTest01", "AbAndFazelab" })
            await connection.ExecuteAsync($"CREATE DATABASE [{db}]");
        await connection.ExecuteAsync("""
            CREATE TABLE CustomerWarehouse.dbo.Clients(
                ZoneId int, CustomerNumber int, VillageId int, ReadingNumber varchar(20), ZoneTitle nvarchar(40),
                FirstName nvarchar(40), SureName nvarchar(40), Address nvarchar(100), PostalCode varchar(12), MeterSerialBody varchar(20),
                DomesticCount int, EmptyCount int, CommercialCount int, OtherCount int, FamilyCount int,
                UsageTitle nvarchar(30), WaterDiameterTitle nvarchar(30), MainSiphonTitle nvarchar(30), ContractCapacity int,
                MobileNo varchar(12), NationalId varchar(11), UsageId int, SewageRegisterDateJalali varchar(10), ToDayJalali varchar(10));
            CREATE TABLE CustomerWarehouse.dbo.Bills(
                ZoneId int, CustomerNumber int, RegisterDay varchar(10), OldDbSerial int, CounterStateTitle nvarchar(30),
                PreviousDay varchar(10), NextDay varchar(10), Duration int, PreviousNumber int, NextNumber int,
                Consumption int, ConsumptionAverage int, PreDebt int, Item16 int, Item6 int, Item7 int, Item3 int, Item1 int, Item11 int,
                Item12 int, Item2 int, Item4 int, Item5 int, Payable int, SumItems int, Deadline varchar(10), BillId varchar(13), PayId varchar(13),
                CounterStateCode int, DomesticCount int, CommercialCount int, OtherCount int, ContractCapacity int, Item10 int);
            CREATE TABLE CustomerWarehouse.dbo.BillIdTags(Id int, TagId int, BillId varchar(13), ExpireDateJalali varchar(10), CreateDateTime datetime2);
            CREATE TABLE CustomerWarehouse.dbo.Tags(Id int, TagGroupId int, StringCode varchar(4));
            CREATE TABLE CustomerWarehouse.dbo.TagGroups(Id int, MainTagGroupId int, StringCode varchar(3));
            CREATE TABLE Db70.dbo.T41(C0 int, StringCode varchar(4));
            CREATE TABLE Db70.dbo.T51(C0 int, StringCode varchar(16));
            CREATE TABLE Db70.dbo.Village(ZoneId int, VillageId int, StringCode varchar(16));
            CREATE TABLE CounterReadingTest01.dbo.CounterState(MoshtarakinId int, ZoneId int, IsActive bit);
            INSERT CustomerWarehouse.dbo.Clients VALUES
                (120000,1,1,'123456','Zone','First','Last','Address','123','234',1,0,0,0,1,'Domestic','1','1',0,'09123456789','1234567890',1,'1400/01/01',NULL);
            INSERT CustomerWarehouse.dbo.Bills VALUES
                (120000,1,'1405/01/01',3,'Normal','1404/12/01','1405/01/01',30,100,110,10,10,0,0,0,0,0,100000,0,0,0,0,0,100000,100000,'1405/02/01','1234567890123','1234567890124',1,1,0,0,0,0),
                (120000,1,'1405/01/02',4,'Normal','1404/12/01','1405/01/02',31,100,111,11,11,0,0,0,0,0,100000,0,0,0,0,0,100000,100000,'1405/02/01','1234567890123','1234567890125',1,1,0,0,0,0);
            INSERT Db70.dbo.T41 VALUES (1,'1234');
            INSERT Db70.dbo.T51 VALUES (120000,'1012345678901234');
            INSERT CounterReadingTest01.dbo.CounterState VALUES (1,120000,1),(1,120000,1);
            INSERT CustomerWarehouse.dbo.TagGroups VALUES (11,11,'ABC');
            INSERT CustomerWarehouse.dbo.Tags VALUES (5,11,'DEFG'),(6,11,'XXXX');
            INSERT CustomerWarehouse.dbo.BillIdTags VALUES (50,5,'1234567890123','',GETDATE());
            """);
        await connection.ExecuteAsync("USE AbAndFazelab; EXEC('CREATE FUNCTION dbo.PersianToMiladi(@date varchar(10)) RETURNS varchar(10) AS BEGIN RETURN @date END');");
        CollectBillsQueryService export = new(config);
        var row = Assert.Single(await export.Get(new("1405/01/01", "1405/01/01")));
        Assert.EndsWith("10123456789012341234ABCDEFG", row.Row);
        Assert.Contains("1234567890124", row.Row);
        Assert.DoesNotContain("1234567890125", row.Row);
        Assert.Empty(await export.Get(new("1405/01/03", "1405/01/03")));
    }
}


public sealed class CollectBillsDockerFactAttribute : FactAttribute
{
    public CollectBillsDockerFactAttribute()
    {
        if (string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("ABAN360_COLLECTBILLS_TEST_SQL")))
            Skip = "Run scripts/test-collect-bills.ps1 -WithDocker for the disposable SQL Server integration test.";
    }
}

