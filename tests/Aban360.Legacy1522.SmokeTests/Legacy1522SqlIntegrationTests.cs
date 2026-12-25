using System.Net;
using System.Reflection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Aban360.ClaimPool.Domain.Features.Land.Entities;
using Aban360.ClaimPool.Persistence.Features.Land.Queries.Contracts;
using Aban360.UserPool.Domain.Features.Auth.Dto.Commands;
using Aban360.UserPool.Domain.Features.Auth.Entities;
using Aban360.UserPool.Persistence.Features.Auth.Queries.Contracts;
using DNTPersianUtils.Core;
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
        // Actual Examination and second tracking inserts for simultaneous, distinct requests.
        await db.ExecuteAsync("ALTER TABLE CustomerWarehouse.dbo.OpLog DROP CONSTRAINT CK_ForceOpLogFailure");
        string[] workDays = Enumerable.Range(1, 10).Select(offset => DateTime.Today.AddDays(offset))
            .Where(day => day.DayOfWeek != DayOfWeek.Friday).Take(4).Select(day => day.ToShortPersianDateString()).ToArray();
        await db.ExecuteAsync("""
            INSERT INTO AbAndFazelab.dbo.ExaminationSchedule
                (ExaminerId,ExaminerCode,ExaminerName,ZoneId,ZoneTitle,IsRoosta,FromEshterak,ToEshterak,IsActive,Day0,Day1,Day2,Day3,Day4,Day5,Day6,Day7,InsertDateTime)
            VALUES (NEWID(),42,'Examiner',110001,'Zone',0,' 100000 ',' 200000 ',1,1,1,1,1,1,1,1,0,GETDATE()),
                   (NEWID(),1,'Out of range',110001,'Zone',0,'200001','300000',1,1,1,1,1,1,1,1,0,GETDATE()),
                   (NEWID(),2,'Wrong rural flag',110001,'Zone',1,'100000','200000',1,1,1,1,1,1,1,1,0,GETDATE());
            """);
        Legacy1522Result[] scheduled = await Task.WhenAll(
            Task.Run(() => Register(connectionString, 2, Input(Bill, 1, "4444444444"), workDays)),
            Task.Run(() => Register(connectionString, 3, Input(ThirdBill, 2), workDays)));
        Assert.All(scheduled, result => { Assert.Equal(200, result.StatusCode); Assert.Equal(2, result.Messages.Count); Assert.NotNull(result.RegistrationSms); });
        Assert.Equal(workDays.Skip(2).ToArray(), (await db.QueryAsync<string>("SELECT DayJalali FROM AbAndFazelab.dbo.Examination WHERE ExaminerCode=42 ORDER BY DayJalali")).ToArray());
        Assert.Equal(2, await Count(db, "AbAndFazelab.dbo.Tracking WHERE Status=10"));
        Assert.Equal(2, await Count(db, "AbAndFazelab.dbo.Examination"));
        Assert.Equal(logs + 2, await Count(db, "CustomerWarehouse.dbo.OpLog"));

        // The shared filter must support both rural and urban schedules without mixing them.
        IConfiguration scheduleConfig = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
            { ["ConnectionStrings:ReportConnection"] = connectionString }).Build();
        IExaminationScheduleQueryService scheduleService = (IExaminationScheduleQueryService)Activator.CreateInstance(
            typeof(ILegacy1522RegistrationService).Assembly.GetType("Aban360.ClaimPool.Persistence.Features.Request.Commands.Implementations.ExaminationScheduleQueryService", true)!, scheduleConfig)!;
        Assert.Equal(42, Assert.Single(await scheduleService.Get(Zone, " 123456 ", false)).AssessmentCode);
        Assert.Equal(2, Assert.Single(await scheduleService.Get(Zone, "123456", true)).AssessmentCode);
        await db.ExecuteAsync("""
            INSERT INTO AbAndFazelab.dbo.ExaminationSchedule
                (ExaminerId,ExaminerCode,ExaminerName,ZoneId,ZoneTitle,IsRoosta,FromEshterak,ToEshterak,IsActive,Day0,Day1,Day2,Day3,Day4,Day5,Day6,Day7,InsertDateTime)
            VALUES (NEWID(),43,'Second examiner',110001,'Zone',0,'100000','200000',1,1,1,1,1,1,1,1,0,GETDATE());
            """);
        Assert.Equal(new[] { 42, 43 }, (await scheduleService.Get(Zone, "123456", false)).Select(s => s.AssessmentCode).OrderBy(code => code).ToArray());
        await db.ExecuteAsync("DELETE FROM AbAndFazelab.dbo.ExaminationSchedule WHERE ExaminerCode=43");

        // A failure in the appointment transaction, after updating/inserting Tracking, must roll that transaction back only.
        await db.ExecuteAsync("ALTER TABLE AbAndFazelab.dbo.Examination WITH NOCHECK ADD CONSTRAINT CK_ForceAssessmentFailure CHECK (ExaminerCode < 0)");
        Legacy1522Result saleWithoutAppointment = await Register(connectionString, 2, Input(Bill, 1, "5555555555"), workDays);
        Assert.Equal(200, saleWithoutAppointment.StatusCode);
        Assert.NotNull(saleWithoutAppointment.RegistrationSms);
        Assert.Empty(saleWithoutAppointment.Messages);
        int failedAppointmentTrack = Assert.IsType<int>(saleWithoutAppointment.RegisteredTrackNumber);
        Assert.Equal(1, await Count(db, "AbAndFazelab.dbo.Tracking WHERE TrackNumber=@track AND Status=0 AND IsConsiderd=0", new { track = failedAppointmentTrack }));
        Assert.Equal(1, await Count(db, "AbAndFazelab.dbo.Tracking WHERE TrackNumber=@track", new { track = failedAppointmentTrack }));
        Assert.Equal(1, await Count(db, "[110001].dbo.moshtrak WHERE TrackingNumber=@track AND sabt=0", new { track = failedAppointmentTrack }));
        Assert.Equal(1, await Count(db, "AbAndFazelab.dbo.Key2Requests WHERE TrackNumber=@track", new { track = failedAppointmentTrack }));
        Assert.Equal(2, await Count(db, "AbAndFazelab.dbo.Examination"));
        Assert.Equal(logs + 3, await Count(db, "CustomerWarehouse.dbo.OpLog"));
        await db.ExecuteAsync("ALTER TABLE AbAndFazelab.dbo.Examination DROP CONSTRAINT CK_ForceAssessmentFailure");

        // If a schedule/calendar lookup itself fails, the after-sale request still commits successfully.
        await db.ExecuteAsync("UPDATE [110001].dbo.moshtrak SET sabt=1 WHERE radif=124 AND sabt=0");
        Legacy1522Result afterSaleWithoutAppointment = await Register(connectionString, 3, Input(OtherBill, 2), workDays, failHoliday: true);
        Assert.Equal(200, afterSaleWithoutAppointment.StatusCode);
        Assert.NotNull(afterSaleWithoutAppointment.RegistrationSms);
        Assert.Empty(afterSaleWithoutAppointment.Messages);
        int failedLookupTrack = Assert.IsType<int>(afterSaleWithoutAppointment.RegisteredTrackNumber);
        Assert.Equal(1, await Count(db, "AbAndFazelab.dbo.Tracking WHERE TrackNumber=@track AND Status=0 AND IsConsiderd=0", new { track = failedLookupTrack }));
        Assert.Equal(1, await Count(db, "[110001].dbo.moshtrak WHERE TrackingNumber=@track AND sabt=0", new { track = failedLookupTrack }));
        Assert.Equal(2, await Count(db, "AbAndFazelab.dbo.Examination"));
        Assert.Equal(logs + 4, await Count(db, "CustomerWarehouse.dbo.OpLog"));


    }

    private static Legacy1522Input Input(string bill, int service, string national = "1111111111") => new()
    { BillId = bill, NeighbourBillId = bill, ServiceId = service, NationalId = national, CId = "09120000000", NotificationMobile = "09120000000", Voice = "fixture.wav", CounterNumber = 123, Empty = 2 };

    private static async Task<Legacy1522Result> Register(string connectionString, int key, Legacy1522Input input, string[]? workDays = null, bool failHoliday = false)
    {
        // SQL writes, subscription schedule lookup and service mapping are production code.
        // Member enrichment, holiday/leave lists and examiner contacts are controlled fixtures; no SMS is sent.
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
        IExaminationScheduleQueryService schedule = (IExaminationScheduleQueryService)Activator.CreateInstance(
            assembly.GetType("Aban360.ClaimPool.Persistence.Features.Request.Commands.Implementations.ExaminationScheduleQueryService", true)!, configuration)!;
        IOfficialHolidayQueryService holiday = (IOfficialHolidayQueryService)FixtureProxy.For(typeof(IOfficialHolidayQueryService), (_, _) =>
            failHoliday ? Task.FromException<ICollection<OfficialHoliday>>(new InvalidOperationException("Fixture calendar failure")) : Task.FromResult<ICollection<OfficialHoliday>>(workDays is null ? [] : [new() { DateJalali = workDays[0] }]));
        IExaminerOffQueryService off = (IExaminerOffQueryService)FixtureProxy.For(typeof(IExaminerOffQueryService), (_, _) =>
            Task.FromResult<IEnumerable<AssessmentOffGetDto>>(workDays is null ? [] :
                [new() { AssessmentCode = 42, OffDateJalali = workDays[1] }, new() { AssessmentCode = 42, OffDateJalali = workDays[2], IsCanceled = true }]));
        IUserQueryService examiner = (IUserQueryService)FixtureProxy.For(typeof(IUserQueryService), (method, args) =>
            method.Name == "Get" && (string)args[0]! == "42" ? Task.FromResult<User?>(new() { Username = "42", FullName = "Examiner", Mobile = "09121111111" }) : throw new InvalidOperationException(method.Name));
        ConstructorInfo constructor = Assert.Single(type.GetConstructors());
        object[] constructorArgs = constructor.GetParameters().Select(parameter => parameter.ParameterType == typeof(IConfiguration) ? (object)configuration
            : parameter.ParameterType == typeof(IHttpContextAccessor) ? accessor
            : parameter.ParameterType == typeof(IMoshtrakService) ? mapping
            : parameter.ParameterType == typeof(ICommonMemberQueryService) ? members
            : parameter.ParameterType == typeof(IExaminationScheduleQueryService) ? schedule
            : parameter.ParameterType == typeof(IOfficialHolidayQueryService) ? holiday
            : parameter.ParameterType == typeof(IExaminerOffQueryService) ? off
            : parameter.ParameterType == typeof(IUserQueryService) ? examiner
            : parameter.ParameterType.IsGenericType && parameter.ParameterType.GetGenericTypeDefinition() == typeof(ILogger<>)
                ? typeof(NullLogger<>).MakeGenericType(type).GetField("Instance")!.GetValue(null)!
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
            CREATE TABLE AbAndFazelab.dbo.Tracking(TrackID uniqueidentifier PRIMARY KEY,TrackNumber decimal(18,0),ZoneID nvarchar(6),DateAndTime datetime,DateTimeJalali nvarchar(63),BillID nvarchar(13),ServiceGroup_FK int,Status int,RequestOrigin int,IsConsiderd bit,InserrtedBy int,Description nvarchar(1000),Caller nvarchar(11),NotificationMobile nvarchar(11),NeighbourBillId nvarchar(13),AbBahaServiceId int,AbBahaServiceTitle nvarchar(255),C17 bit,C18 nvarchar(255),C19 bit,C20 nvarchar(255),C21 nvarchar(255),C22 nvarchar(255),C23 nvarchar(255),C24 nvarchar(255));
            CREATE TABLE AbAndFazelab.dbo.ExaminationSchedule(ExaminerId uniqueidentifier,ExaminerCode int,ExaminerName nvarchar(100),ZoneId int,ZoneTitle nvarchar(100),IsRoosta bit,FromEshterak nvarchar(20),ToEshterak nvarchar(20),IsActive bit,Day0 int,Day1 int,Day2 int,Day3 int,Day4 int,Day5 int,Day6 int,Day7 int,InsertDateTime datetime);
            CREATE TABLE AbAndFazelab.dbo.Examination(Id uniqueidentifier PRIMARY KEY,TrackNumber decimal(18,0),BillId nvarchar(15),ExaminerCode int,ExaminerName nvarchar(100),ExaminerMobile nvarchar(15),DayJalali nvarchar(10),DayMiladi datetime,ZoneId int,ResultId int,SetResultDateTime datetime,ResultDescription nvarchar(max),TrackId uniqueidentifier,TrackIdResult uniqueidentifier,X1 nvarchar(50),Y1 nvarchar(50),X2 nvarchar(50),Y2 nvarchar(50),Accuracy float,FaseleKhakiA float,FaseleKhakiF float,FaseleAsphaultA float,FaseleAsphaultF float,FaseleSangA float,FaseleSangF float,FaseleOtherA float,FaseleOtherF float,OmgheZirzamin float,ChahAbBaran float,HasMap bit,ArzeshMelk float,Eshterak nvarchar(20),Arse float,KarbariId int,AllInJson nvarchar(max));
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
