using System.Reflection;
using Aban360.Common.ApplicationUser;
using Aban360.Common.BaseEntities;
using Aban360.OldCalcPool.Application.Features.WaterReturn.Handlers.Commands.Contracts;
using Aban360.OldCalcPool.Application.Features.WaterReturn.Validations;
using Aban360.OldCalcPool.Domain.Features.Processing.Dto.Commands;
using Aban360.OldCalcPool.Domain.Features.WaterReturn.Dto.Commands;
using Aban360.ReportPool.Persistence.Features.WaterInvoice.Contracts;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Configuration;
using Aban360.Common.Exceptions;
using Aban360.OldCalcPool.Domain.Constants;
using Aban360.OldCalcPool.Persistence.Features.WaterReturn.Command.Implementations;
using Aban360.OldCalcPools.Domain.Features.WaterReturn.Dto.Queries;
using Dapper;
using Microsoft.Data.SqlClient;
using Xunit;

public sealed class PositiveModificationRemovalTests
{
    private const string Variable = "ABAN360_POSITIVE_REMOVE_DOCKER_SQL";

    public sealed class DockerFactAttribute : FactAttribute
    {
        public DockerFactAttribute()
        {
            if (string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable(Variable)))
                Skip = "Use Run-PositiveModificationRemoval-Docker.ps1";
        }
    }

    [Theory]
    [InlineData("5", 1, 500, 2000)]
    [InlineData("5", 1, -500, 1000)]
    [InlineData("3", 1, 500, 2000)]
    [InlineData("3", 1, -500, 1000)]
    [InlineData("4", 1, 500, 1000)]
    [InlineData("4", 1, -500, 2000)]
    [InlineData("4", 2, 500, 2000)]
    [InlineData("5", 1, 0, 1500)]
    public void RemovalPreservesSignedAmount(string type, int cause, long amount, long expected)
    {
        WaterReturnDebt debt = new(type, cause, amount);
        Assert.Equal(expected, 1500 + debt.OnRemoval);
        Assert.Equal(1500L, expected + debt.OnConfirmation);
    }

    [DockerFact]
    public async Task IsolatedDeletionAndRollback()
    {
        using SqlConnection db = new(Environment.GetEnvironmentVariable(Variable)!);
        await db.OpenAsync();
        Assert.StartsWith("127.0.0.1,", db.DataSource);
        Assert.Equal(0, await db.ExecuteScalarAsync<int>("SELECT COUNT(*) FROM sys.databases WHERE database_id > 4"));
        foreach (string name in new[] { "140000", "CustomerWarehouse", "Atlas" })
            await db.ExecuteAsync($"CREATE DATABASE [{name}]");

        await db.ExecuteAsync("""
            CREATE TABLE [140000].dbo.REPAIR(id int PRIMARY KEY,town int,radif int, [type] int, elat int,
                date_bed varchar(10),pri_date varchar(10),today_date varchar(10),pri_no int,today_no int,baha bigint,
                jalase_no int, eshtrak int, barge int, abon_fas int, fas_baha int, ab_baha int, ztadil int,
                masraf int, shahrdari int, modat int, mohlat int, abon_ab int, pard int, jam int, cod_vas int,
                ghabs int, del int, cod_enshab int, enshab int, serial int, ser int, zaribfasl int, ab_10 int,
                ab_20 int, tedad_vahd int, ted_khane int, tedad_mas int, tedad_tej int, noe_va int, jarime int,
                masjar int, sabt int, rate int, operator int, mamor int, taviz_date int, zarib_cntr int,
                zabresani int, zarib_d int, tafavot int, mas_hadar int, ab_hadar int, range_mas int,
                taf_back int, ted_ghabs int, TAB_ABN_A int, TAB_ABN_F int, TABS_FA int, bodjeh int, group1 int,
                FAZ int, CHK_KARBARI int, C200 int, edareh_k int, date_sbt int, Avarez int);
            SELECT TOP (0) IDENTITY(int,1,1) ArchiveId,* INTO [140000].dbo.H_REPAIR FROM [140000].dbo.REPAIR;
            INSERT [140000].dbo.REPAIR(id,town,radif,[type],elat,date_bed,pri_date,today_date,pri_no,today_no,baha,jalase_no)
            SELECT id,140000,42,t,1,'1405/03/01','1405/01/01','1405/02/01',10,20,500,89
            FROM (VALUES (7,4),(8,5)) v(id,t);
            SELECT 140000 town,42 radif,'123456789' bill_id,1500 bed_bes,1 n_ab,1 n_faz,'' G_inst_fas INTO [140000].dbo.members;
            SELECT '123456789' BillId,1500 Debt INTO CustomerWarehouse.dbo.WaterDebt;
            SELECT 140000 town,42 radif,89 jalase_no,3 TransactionKind,1 IsConfirmed,0 IsDeleted,4 [type],1 elat INTO Atlas.dbo.autoback FROM (VALUES (1),(2),(3)) v(n);
            SELECT 140000 town,42 radif,90 id,0 del INTO [140000].dbo.bed_bes;
            SELECT id,140000 ZoneId,42 CustomerNumber,'123456789' BillId,t TypeCode,'1405/03/01' RegisterDay,
                '1405/01/01' PreviousDay,'1405/02/01' NextDay,10 PreviousNumber,20 NextNumber,500 SumItems,0 OldDbDel,0 CounterStateCode
            INTO CustomerWarehouse.dbo.Bills FROM (VALUES (70,3),(80,5),(90,1),(71,3)) v(id,t);
            """);
        RepairGetDto repair = new() { Id = 7, Town = 140000, Radif = 42, Type = "4", Elat = 1,
            DateBed = "1405/03/01", Baha = 500, JalaseNo = 89 };
        using (SqlTransaction tx = db.BeginTransaction())
        {
            PositiveModificationRemoval service = new(db, tx);
            await Assert.ThrowsAsync<ReturnedBillException>(() =>
                service.Remove(repair, "123456789", "140000", CancellationToken.None));
            tx.Rollback();
        }
        await db.ExecuteAsync("DELETE CustomerWarehouse.dbo.Bills WHERE Id=71");
        async Task Remove(bool fail)
        {
            using SqlTransaction tx = db.BeginTransaction();
            PositiveModificationRemoval service = new(db, tx);
            Task<int> Run() => service.Remove(repair, "123456789", "140000", CancellationToken.None);
            if (fail)
            {
                await Assert.ThrowsAsync<ReturnedBillException>(() => Run());
                tx.Rollback();
                return;
            }
            await Run();
            tx.Commit();
        }
        await db.ExecuteAsync("UPDATE Atlas.dbo.autoback SET IsDeleted=1");
        await Remove(true);
        Assert.Equal(2, await db.ExecuteScalarAsync<int>("SELECT COUNT(*) FROM [140000].dbo.REPAIR"));
        Assert.Equal(3, await db.ExecuteScalarAsync<int>("SELECT COUNT(*) FROM CustomerWarehouse.dbo.Bills"));
        Assert.Equal(0, await db.ExecuteScalarAsync<int>("SELECT COUNT(*) FROM [140000].dbo.H_REPAIR"));
        Assert.Equal(1500, await db.QuerySingleAsync<int>("SELECT Debt FROM CustomerWarehouse.dbo.WaterDebt"));
        Assert.Equal(1500, await db.QuerySingleAsync<int>("SELECT bed_bes FROM [140000].dbo.members"));

        await db.ExecuteAsync("UPDATE Atlas.dbo.autoback SET IsDeleted=0");
        await Remove(false);
        await Remove(true);
        Assert.Equal(7, await db.QuerySingleAsync<int>("SELECT id FROM [140000].dbo.H_REPAIR"));
        Assert.Equal(8, await db.QuerySingleAsync<int>("SELECT id FROM [140000].dbo.REPAIR"));
        Assert.Equal(new[] { 80, 90 }, (await db.QueryAsync<int>("SELECT Id FROM CustomerWarehouse.dbo.Bills ORDER BY Id")).ToArray());
        Assert.Equal(3, await db.ExecuteScalarAsync<int>("SELECT SUM(IsDeleted) FROM Atlas.dbo.autoback"));
        Assert.Equal(1000, await db.QuerySingleAsync<int>("SELECT Debt FROM CustomerWarehouse.dbo.WaterDebt"));
        Assert.Equal(1000, await db.QuerySingleAsync<int>("SELECT bed_bes FROM [140000].dbo.members"));
        Assert.Equal(0, await db.QuerySingleAsync<int>("SELECT del FROM [140000].dbo.bed_bes"));
        Assert.Equal(0, await db.QuerySingleAsync<int>("SELECT OldDbDel FROM CustomerWarehouse.dbo.Bills WHERE Id=90"));
        await db.ExecuteAsync("""
            CREATE TABLE CustomerWarehouse.dbo.OpLog(UserId uniqueidentifier,DisplayName nvarchar(max),UserName nvarchar(max),
                Ip varchar(50),SystemInfo nvarchar(max),RegisterDateTime datetime2,Description nvarchar(max),Scope nvarchar(max));
            """);
        foreach ((string type, int amount, int expected) in new[] {
            ("5", 500, 2000), ("5", -500, 1000), ("3", -500, 1000), ("4", 500, 1000) })
        {
            bool positive = type == "4";
            await db.ExecuteAsync("""
                DELETE [140000].dbo.H_REPAIR;
                DELETE [140000].dbo.REPAIR;
                DELETE CustomerWarehouse.dbo.OpLog;
                DELETE CustomerWarehouse.dbo.Bills WHERE Id <> 90;
                UPDATE CustomerWarehouse.dbo.Bills SET OldDbDel=@returned;
                UPDATE [140000].dbo.bed_bes SET del=@returned;
                UPDATE [140000].dbo.members SET bed_bes=1500;
                UPDATE CustomerWarehouse.dbo.WaterDebt SET Debt=1500;
                UPDATE Atlas.dbo.autoback SET IsDeleted=0, [type]=@type, TransactionKind=@kind;
                INSERT [140000].dbo.REPAIR(id,town,radif,[type],elat,date_bed,pri_date,today_date,pri_no,today_no,baha,jalase_no)
                VALUES (7,140000,42,@type,1,'1405/03/01','1405/01/01','1405/02/01',10,20,@amount,89);
                INSERT CustomerWarehouse.dbo.Bills VALUES
                    (70,140000,42,'123456789',@code,'1405/03/01','1405/01/01','1405/02/01',10,20,@signed,0,0);
                """, new { type, amount, returned = positive ? 0 : 1, code = positive ? 3 : 5,
                    kind = positive ? 3 : type == "3" ? 2 : 1, signed = positive ? amount : -amount });
            repair.Type = type;
            repair.Baha = amount;
            repair.PriNo = 10;
            repair.TodayNo = 20;
            repair.PriDate = "1405/01/01";
            repair.TodayDate = "1405/02/01";
            await RunHandler(repair);
            Assert.Equal(expected, await db.QuerySingleAsync<int>("SELECT Debt FROM CustomerWarehouse.dbo.WaterDebt"));
            Assert.Equal(expected, await db.QuerySingleAsync<int>("SELECT bed_bes FROM [140000].dbo.members"));
            Assert.Equal(90, await db.QuerySingleAsync<int>("SELECT Id FROM CustomerWarehouse.dbo.Bills"));
            Assert.Equal(0, await db.QuerySingleAsync<int>("SELECT OldDbDel FROM CustomerWarehouse.dbo.Bills"));
            Assert.Equal(0, await db.QuerySingleAsync<int>("SELECT del FROM [140000].dbo.bed_bes"));
            Assert.Equal(0, await db.ExecuteScalarAsync<int>("SELECT COUNT(*) FROM [140000].dbo.REPAIR"));
            Assert.Equal(amount, await db.QuerySingleAsync<int>("SELECT baha FROM [140000].dbo.H_REPAIR"));
            Assert.Equal(1, await db.ExecuteScalarAsync<int>("SELECT COUNT(*) FROM CustomerWarehouse.dbo.OpLog"));
            Console.WriteLine($"PASS type={type}, baha={amount}, both balances: 1500 -> {expected}");
        }
    }

    private static async Task RunHandler(RepairGetDto repair)
    {
        IConfiguration config = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["ConnectionStrings:ReportConnection"] = Environment.GetEnvironmentVariable(Variable)
        }).Build();
        DefaultHttpContext http = new();
        http.Connection.RemoteIpAddress = System.Net.IPAddress.Loopback;
        http.Request.Headers["User-Agent"] = "Mozilla/5.0";
        Type handlerType = typeof(IReturnedBillRemoveHandler).Assembly.GetTypes().Single(t => t.Name == "ReturnedBillRemoveHandler");
        Type queryType = typeof(IBillQueryService).Assembly.GetTypes().Single(t =>
            t.Name == "BillQueryService" && typeof(IBillQueryService).IsAssignableFrom(t));
        object Dependency(ParameterInfo parameter)
        {
            Type t = parameter.ParameterType;
            if (t == typeof(IConfiguration)) return config;
            if (t == typeof(IHttpContextAccessor)) return new HttpContextAccessor { HttpContext = http };
            if (t == typeof(IBillQueryService)) return Activator.CreateInstance(queryType, config)!;
            if (t.IsInstanceOfType(new WaterReturnedRemoveValidator())) return new WaterReturnedRemoveValidator();
            ReadStub stub = (ReadStub)DispatchProxy.Create(t, typeof(ReadStub));
            stub.Repair = repair;
            return stub;
        }
        object[] args = handlerType.GetConstructors().Single().GetParameters().Select(Dependency).ToArray();
        IReturnedBillRemoveHandler handler = (IReturnedBillRemoveHandler)Activator.CreateInstance(handlerType, args)!;
        await handler.Handle(new WaterReturedRemoveInputDto { Id = 7, ZoneId = 140000, CustomerNumber = 42,
            BillId = "123456789" }, new AppUserManual(), CancellationToken.None);
    }

    public class ReadStub : DispatchProxy
    {
        public RepairGetDto Repair { get; set; } = null!;
        protected override object Invoke(MethodInfo? method, object?[]? args) => method!.Name switch
        {
            "IsOperationValid" => Task.FromResult(true),
            "IsUserInZone" => Task.FromResult<IEnumerable<int>>(new[] { 140000 }),
            "GetAfterDate" => Task.FromResult(0),
            "Get" when method.ReturnType == typeof(Task<RepairGetDto>) => Task.FromResult(Repair),
            "Get" when method.ReturnType == typeof(Task<MemberInfoGetDto>) =>
                Task.FromResult(new MemberInfoGetDto { BillId = "123456789" }),
            "Get" when Repair.Type != "4" => Task.FromResult<IEnumerable<BedBesCreateDto>>(
                new[] { new BedBesCreateDto { Id = 90, Town = 140000, Radif = 42, Del = true } }),
            _ => throw new InvalidOperationException(method.ToString())
        };
    }
}
