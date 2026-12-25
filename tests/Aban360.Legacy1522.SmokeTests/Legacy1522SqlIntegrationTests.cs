using System.Net;
using System.Reflection;
using Aban360.ClaimPool.Application.Features.Request.Handler.Commands.Create.Implementations;
using Aban360.ClaimPool.Application.Features.Request.Services;
using Aban360.ClaimPool.Domain.Features.Request.Dto.Commands;
using Aban360.ClaimPool.Domain.Features.Request.Dto.Queries;
using Aban360.ClaimPool.Persistence.Features.Request.Commands.Contracts;
using Aban360.ClaimPool.Persistence.Features.Request.Queries.Contracts;
using Aban360.Common.BaseEntities;
using Aban360.Common.Db.Services;
using Dapper;
using Microsoft.AspNetCore.Http;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.Configuration;
using Xunit;

public sealed class Legacy1522SqlFactAttribute : FactAttribute
{
    public Legacy1522SqlFactAttribute()
    {
        if (string.IsNullOrEmpty(Environment.GetEnvironmentVariable("ABAN360_LEGACY1522_SQL_PORT")))
            Skip = "Run Run-DockerIntegration.ps1 to provision an isolated SQL Server.";
    }
}

public sealed class Legacy1522SqlIntegrationTests
{
    private const int Zone = 110001;
    private const string Bill = "12312311";
    private const string OtherBill = "12412311";
    private const string ThirdBill = "12512311";

    [Legacy1522SqlFact]
    public async Task SQL_registration_duplicate_archive_concurrency_and_OpLog_rollback()
    {
        Assert.True(int.TryParse(Environment.GetEnvironmentVariable("ABAN360_LEGACY1522_SQL_PORT"), out int port));
        Assert.InRange(port, 1, 65535);
        string? password = Environment.GetEnvironmentVariable("ABAN360_LEGACY1522_SQL_PASSWORD");
        Assert.False(string.IsNullOrWhiteSpace(password));
        string connectionString = new SqlConnectionStringBuilder { DataSource = $"127.0.0.1,{port}", InitialCatalog = "master",
            UserID = "sa", Password = password, Encrypt = true, TrustServerCertificate = true, ConnectTimeout = 3 }.ConnectionString;
        await using SqlConnection db = new(connectionString);
        await OpenWhenReady(db);

        // Never reuse populated databases, even if somebody sets the environment variables manually.
        Assert.Equal(0, await db.ExecuteScalarAsync<int>("SELECT COUNT(*) FROM sys.databases WHERE name IN ('Db70','110001','AbAndFazelab','CustomerWarehouse')"));
        foreach (string name in new[] { "Db70", "110001", "AbAndFazelab", "CustomerWarehouse" })
            await db.ExecuteAsync($"CREATE DATABASE [{name}]");
        await CreateSchema(db);

        Legacy1522Input saleInput = Input(Bill, 2, "1111111111");
        Legacy1522Result sale = await Register(connectionString, 2, saleInput);
        Assert.Equal(200, sale.StatusCode);
        int saleTrack = Assert.IsType<int>(sale.RegisteredTrackNumber);
        Assert.Equal(1, await Count(db, "[110001].dbo.moshtrak WHERE TrackingNumber=@track AND s0=1 AND s1=1 AND s26=1 AND s27=1 AND ICT_CO='1522'", new { track = saleTrack }));
        Assert.Equal(1, await Count(db, "AbAndFazelab.dbo.Key2Requests WHERE TrackNumber=@track", new { track = saleTrack }));
        Legacy1522Result duplicate = await Register(connectionString, 2, saleInput);
        Assert.Equal(409, duplicate.StatusCode);
        Assert.Equal(saleTrack.ToString(), duplicate.Message);

        Legacy1522Result afterSale = await Register(connectionString, 3, Input(Bill, 2));
        Assert.Equal(200, afterSale.StatusCode);
        Assert.Equal(1, await Count(db, "[110001].dbo.moshtrak WHERE TrackingNumber=@track AND radif=123 AND s4=1 AND ted_khane=5 AND sif_5=6", new { track = afterSale.RegisteredTrackNumber }));
        Assert.Equal(409, (await Register(connectionString, 3, Input(Bill, 3))).StatusCode);

        await db.ExecuteAsync("""
            INSERT INTO [110001].dbo.moshtrak(town,radif,par_no) VALUES(110001,124,'OLD-1');
            INSERT INTO [110001].dbo.kart VALUES('OLD-1',110001,124,111),('OLD-1',110001,125,222);
            """);
        Assert.Equal(200, (await Register(connectionString, 3, Input(OtherBill, 3))).StatusCode);
        Assert.Equal(1, await Count(db, "[110001].dbo.moshtrak WHERE par_no='OLD-1' AND sabt=1"));
        Assert.Equal(1, await Count(db, "[110001].dbo.T69 WHERE radif=124 AND amount=111"));
        Assert.Equal(1, await Count(db, "[110001].dbo.kart WHERE radif=125 AND amount=222"));
        Assert.Equal(0, await Count(db, "[110001].dbo.kart WHERE radif=124"));

        for (int i = 0; i < 3; i++)
            Assert.Equal(200, (await Register(connectionString, 4, Input(Bill, 8))).StatusCode);
        Assert.Equal(409, (await Register(connectionString, 4, Input(Bill, 8))).StatusCode);
        Assert.Equal(3, await Count(db, "AbAndFazelab.dbo.Tracking WHERE ServiceGroup_FK=4 AND AbBahaServiceId=78 AND C17=1"));
        Assert.Equal(3, await Count(db, "AbAndFazelab.dbo.SmsColleague"));
        Assert.Equal(3, await Count(db, "AbAndFazelab.dbo.Key4Requests WHERE TrackNumber IS NOT NULL AND CounterNumber=123"));

        // Two concurrent calls for the same sale must create only one tracking and OpLog entry.
        Legacy1522Input concurrentInput = Input(Bill, 1, "2222222222");
        Legacy1522Result[] concurrent = await Task.WhenAll(
            Task.Run(() => Register(connectionString, 2, concurrentInput)),
            Task.Run(() => Register(connectionString, 2, concurrentInput)));
        Assert.Equal(new[] { 200, 409 }, concurrent.Select(result => result.StatusCode).OrderBy(status => status).ToArray());
        Assert.Equal(1, await Count(db, "[110001].dbo.moshtrak WHERE meli_cod='2222222222'"));

        // A pre-existing untracked file must also remain open if its replacement fails to write OpLog.
        await db.ExecuteAsync("""
            INSERT INTO [110001].dbo.moshtrak(town,radif,par_no) VALUES(110001,125,'OLD-2');
            INSERT INTO [110001].dbo.kart VALUES('OLD-2',110001,125,333);
            """);
        int logs = await Count(db, "CustomerWarehouse.dbo.OpLog");
        int tracks = await Count(db, "AbAndFazelab.dbo.Tracking");
        int requests = await Count(db, "[110001].dbo.moshtrak");
        int sms = await Count(db, "AbAndFazelab.dbo.SmsColleague");
        int sequence = await db.ExecuteScalarAsync<int>("SELECT C1 FROM AbAndFazelab.dbo.T0 WHERE C0=1");
        Assert.Equal(tracks, logs);
        Assert.Equal(7, logs);
        Assert.Equal(7, await Count(db, "AbAndFazelab.dbo.Tracking WHERE RequestOrigin=1522 AND InserrtedBy=4096"));
        Assert.Equal(7, await Count(db, "CustomerWarehouse.dbo.OpLog WHERE Description LIKE N'%1522%' AND (Description LIKE N'%12312311%' OR Description LIKE N'%12412311%')"));

        // Deliberately fail the final OpLog insert. No registration, tracking, SMS row, or sequence increment survives.
        await db.ExecuteAsync("ALTER TABLE CustomerWarehouse.dbo.OpLog WITH NOCHECK ADD CONSTRAINT CK_ForceOpLogFailure CHECK (Description IS NULL)");
        await Assert.ThrowsAsync<SqlException>(() => Register(connectionString, 2, Input(ThirdBill, 1, "3333333333")));
        await Assert.ThrowsAsync<SqlException>(() => Register(connectionString, 3, Input(ThirdBill, 2)));
        await Assert.ThrowsAsync<SqlException>(() => Register(connectionString, 4, Input(ThirdBill, 8)));
        Assert.Equal(logs, await Count(db, "CustomerWarehouse.dbo.OpLog"));
        Assert.Equal(tracks, await Count(db, "AbAndFazelab.dbo.Tracking"));
        Assert.Equal(requests, await Count(db, "[110001].dbo.moshtrak"));
        Assert.Equal(sms, await Count(db, "AbAndFazelab.dbo.SmsColleague"));
        Assert.Equal(sequence, await db.ExecuteScalarAsync<int>("SELECT C1 FROM AbAndFazelab.dbo.T0 WHERE C0=1"));
        Assert.Equal(1, await Count(db, "AbAndFazelab.dbo.Key2Requests WHERE NeighbourBillId='12512311' AND TrackNumber IS NULL"));
        Assert.Equal(1, await Count(db, "AbAndFazelab.dbo.Key3Requests WHERE BillId='12512311'"));
        Assert.Equal(1, await Count(db, "AbAndFazelab.dbo.Key4Requests WHERE BillId='12512311' AND TrackNumber IS NULL"));
        Assert.Equal(1, await Count(db, "[110001].dbo.moshtrak WHERE par_no='OLD-2' AND sabt=0"));
        Assert.Equal(1, await Count(db, "[110001].dbo.kart WHERE par_no='OLD-2' AND amount=333"));
        Assert.Equal(0, await Count(db, "[110001].dbo.T69 WHERE par_no='OLD-2'"));
    }

    private static Legacy1522Input Input(string bill, int service, string national = "1111111111") => new()
    { BillId = bill, NeighbourBillId = bill, ServiceId = service, NationalId = national, CId = "09120000000", NotificationMobile = "09120000000", Voice = "fixture.wav", CounterNumber = 123, Empty = 2 };

    private static async Task<Legacy1522Result> Register(string connectionString, int key, Legacy1522Input input)
    {
        // SQL writes and service mapping are production code. Member enrichment and the schedule are controlled
        // fixtures: these tests exercise only the no-appointment branch, and never reach SMS or remote systems.
        IConfiguration configuration = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        { ["ConnectionStrings:ReportConnection"] = connectionString, ["ConnectionStrings:DefaultConnection"] = connectionString }).Build();
        DefaultHttpContext http = new();
        http.Connection.RemoteIpAddress = IPAddress.Loopback;
        http.Request.Headers.UserAgent = "MoshtarakinApi/1.0";
        HttpContextAccessor accessor = new() { HttpContext = http };
        Assembly assembly = typeof(ILegacy1522RegistrationService).Assembly;
        Type type = assembly.GetType("Aban360.ClaimPool.Application.Features.Request.Services.RequestRegistrationService", true)!;
        IT9QueryService services = (IT9QueryService)FixtureProxy.For(typeof(IT9QueryService), (method, _) =>
            method.Name == "GetByTypeId" ? Task.FromResult<IEnumerable<NumericDictionary>>(Enumerable.Range(1, 100).Select(code => new NumericDictionary(code, $"Service {code}"))) : throw new InvalidOperationException(method.Name));
        IMoshtrakService mapping = (IMoshtrakService)Activator.CreateInstance(typeof(IMoshtrakService).Assembly.GetType(typeof(IMoshtrakService).Namespace + ".MoshtrakService", true)!, services)!;
        ICommonMemberQueryService members = (ICommonMemberQueryService)FixtureProxy.For(typeof(ICommonMemberQueryService), (method, args) =>
        {
            ZoneIdAndCustomerNumber member = Assert.IsType<ZoneIdAndCustomerNumber>(args[0]);
            Assert.Equal(Zone, member.ZoneId);
            return Task.FromResult<MemberInfoGetDto?>(new() { ZoneId = Zone, CustomerNumber = member.CustomerNumber,
                BillId = $"{member.CustomerNumber}12311", FirstName = "Test", Surname = "Customer", FullName = "Test Customer", FatherName = "Test", Address = "Fixture address",
                PhoneNumber = "12345678", MobileNumber = "09120000000", NationalCode = "9999999999", PostalCode = "", ReadingNumber = "123456", MainSiphon = "0", SiphonInstallationDateJalali = "" });
        });
        IExaminationScheduleQueryService schedule = (IExaminationScheduleQueryService)FixtureProxy.For(typeof(IExaminationScheduleQueryService), (_, _) => Task.FromResult<IEnumerable<AssessmentScaduleGetDto>>([]));
        ConstructorInfo constructor = Assert.Single(type.GetConstructors());
        object[] constructorArgs = constructor.GetParameters().Select(parameter => parameter.ParameterType == typeof(IConfiguration) ? (object)configuration
            : parameter.ParameterType == typeof(IHttpContextAccessor) ? accessor
            : parameter.ParameterType == typeof(IMoshtrakService) ? mapping
            : parameter.ParameterType == typeof(ICommonMemberQueryService) ? members
            : parameter.ParameterType == typeof(IExaminationScheduleQueryService) ? schedule
            : FixtureProxy.For(parameter.ParameterType, (method, _) => throw new InvalidOperationException($"Unexpected fixture call: {method.Name}"))).ToArray();
        ILegacy1522RegistrationService service = (ILegacy1522RegistrationService)constructor.Invoke(constructorArgs);
        try { return await service.RegisterLegacy1522Async(key, input, default); }
        finally { accessor.HttpContext = null; }
    }

    private static Task<int> Count(SqlConnection db, string from, object? args = null) => db.ExecuteScalarAsync<int>($"SELECT COUNT(*) FROM {from}", args);

    private static async Task OpenWhenReady(SqlConnection db)
    {
        for (int attempt = 0; ; attempt++)
        {
            try { await db.OpenAsync(); return; }
            catch (SqlException) when (attempt < 59) { await Task.Delay(TimeSpan.FromSeconds(2)); }
        }
    }

    private static async Task CreateSchema(SqlConnection db)
    {
        string flags = string.Join(",", Enumerable.Range(0, 49).Select(i => $"s{i} int NOT NULL DEFAULT 0"));
        await db.ExecuteAsync($"""
            CREATE TABLE Db70.dbo.T52(C1 int,C3 int,C9 int,C10 int);
            INSERT INTO Db70.dbo.T52 VALUES(110001,123,123,125);
            CREATE TABLE Db70.dbo.T51(C0 int PRIMARY KEY,C5 bit,C6 nvarchar(20));
            INSERT INTO Db70.dbo.T51 VALUES(110001,0,'1234');
            CREATE TABLE Db70.dbo.T9(C0 int PRIMARY KEY,C1 int,C2 int,C3 nvarchar(100),C10 bit);
            INSERT INTO Db70.dbo.T9 VALUES(1,4,78,'Test water service',1);
            CREATE TABLE [110001].dbo.members(town int,radif int,bill_id nvarchar(15),ask_ab nvarchar(10),ask_fas nvarchar(10),n_faz int,ted_khane int,sif_5 int,sif_6 int,sif_7 int,sif_8 int);
            INSERT INTO [110001].dbo.members VALUES
              (110001,123,'12312311','1400/01/01','1400/01/02',2,5,6,7,8,9),
              (110001,124,'12412311','1400/01/01','1400/01/02',2,5,6,7,8,9),
              (110001,125,'12512311','1400/01/01','1400/01/02',2,5,6,7,8,9);
            CREATE TABLE [110001].dbo.moshtrak(
              Id int IDENTITY PRIMARY KEY,town int,radif int,par_no nvarchar(20),name nvarchar(100),family nvarchar(100),father_nam nvarchar(100),date_ask nvarchar(10),date nvarchar(10),address nvarchar(500),
              meli_cod nvarchar(15),post_cod nvarchar(15),phone_no nvarchar(20),mobile nvarchar(15),ICT_CO nvarchar(20),TrackingNumber int NULL,NeighbourBillID nvarchar(15),eshtrak nvarchar(20),
              arse int,aian int,aian_mas int,aian_tej int,tedad_mas int,tedad_tej int,tedad_vahd int,noe_va int,enshab int,master_sif int,sif_1 int,sif_2 int,sif_3 int,sif_4 int,sif_mosh_1 int,cod_enshab int,
              {flags},edareh_k bit,fix_mas int,BLOCK_COD nvarchar(20),Kargozari int,sh_no nvarchar(20),C99 nvarchar(15),
              sabt bit NOT NULL DEFAULT 0,date_sabt nvarchar(10),sharh nvarchar(500),ask_ab nvarchar(10),ask_fas nvarchar(10),n_faz int,ted_khane int,sif_5 int,sif_6 int,sif_7 int,sif_8 int,mohlat nvarchar(10));
            CREATE TABLE [110001].dbo.kart(par_no nvarchar(20),town int,radif int,amount int);
            CREATE TABLE [110001].dbo.T69(par_no nvarchar(20),town int,radif int,amount int);
            CREATE TABLE AbAndFazelab.dbo.T0(C0 int PRIMARY KEY,C1 int NOT NULL);
            INSERT INTO AbAndFazelab.dbo.T0 VALUES(1,1234567);
            CREATE TABLE AbAndFazelab.dbo.Key2Requests(Id uniqueidentifier PRIMARY KEY,NeighbourBillId nvarchar(15),NationalId nvarchar(15),ServiceId2 int,CallerId nvarchar(15),NotificationMobile nvarchar(15),RegisterDateTime datetime,RegisterDateJalali nvarchar(10),VoiceAddress nvarchar(511),TrackNumber decimal(18,0) NULL);
            CREATE TABLE AbAndFazelab.dbo.Key3Requests(Id uniqueidentifier PRIMARY KEY,BillId nvarchar(15),ServiceId3 int,CallerId nvarchar(15),NotificationMobile nvarchar(15),RegisterDateTime datetime,RegisterDateJalali nvarchar(10));
            CREATE TABLE AbAndFazelab.dbo.Key4Requests(Id uniqueidentifier PRIMARY KEY,BillId nvarchar(15),ServiceId4 int,CallerId nvarchar(15),NotificationMobile nvarchar(15),RegisterDateTime datetime,RegisterDateJalali nvarchar(10),VoiceAddress nvarchar(511),CounterNumber int,TrackNumber decimal(18,0) NULL);
            CREATE TABLE AbAndFazelab.dbo.Tracking(TrackID uniqueidentifier PRIMARY KEY,TrackNumber decimal(18,0),ZoneID nvarchar(6),DateAndTime datetime,DateTimeJalali nvarchar(63),BillID nvarchar(13),ServiceGroup_FK int,Status int,RequestOrigin int,IsConsiderd bit,InserrtedBy int,Description nvarchar(1000),Caller nvarchar(11),NotificationMobile nvarchar(11),NeighbourBillId nvarchar(13),AbBahaServiceId int,AbBahaServiceTitle nvarchar(255),C17 bit,C18 nvarchar(255),C19 bit);
            CREATE TABLE AbAndFazelab.dbo.Examination(Id uniqueidentifier PRIMARY KEY,TrackNumber decimal(18,0),ExaminerMobile nvarchar(15),DayMiladi datetime);
            CREATE TABLE AbAndFazelab.dbo.SmsColleague(Id uniqueidentifier PRIMARY KEY,TrackingId uniqueidentifier,SmsId uniqueidentifier,SmsText nvarchar(max),SmsState int,InsertDateTime datetime);
            CREATE TABLE CustomerWarehouse.dbo.OpLog(Id int IDENTITY PRIMARY KEY,UserId uniqueidentifier,DisplayName nvarchar(100),UserName nvarchar(50),Ip nvarchar(50),SystemInfo nvarchar(max),RegisterDateTime datetime,Description nvarchar(max) NOT NULL,Scope nvarchar(50));
            """);
    }

    public class FixtureProxy : DispatchProxy
    {
        private Func<MethodInfo, object?[], object?> _invoke = null!;
        public static object For(Type type, Func<MethodInfo, object?[], object?> invoke)
        {
            object proxy = Create(type, typeof(FixtureProxy));
            ((FixtureProxy)proxy)._invoke = invoke;
            return proxy;
        }
        protected override object? Invoke(MethodInfo? targetMethod, object?[]? args) => _invoke(targetMethod!, args ?? []);
    }
}
