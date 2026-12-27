using Aban360.Common.ApplicationUser;
using Aban360.Common.Db.Services;
using Aban360.Common.Exceptions;
using Aban360.OldCalcPool.Application.Extentions;
using Aban360.OldCalcPool.Application.Features.WaterReturn.Handlers.Commands.Implementations;
using Dapper;
using Microsoft.AspNetCore.Http;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

public sealed class UpdateLastReturnCauseTestsDocker
{
    private const string Variable = "ABAN360_LAST_CAUSE_DOCKER_SQL";

    public sealed class DockerFactAttribute : FactAttribute
    {
        public DockerFactAttribute()
        {
            if (string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable(Variable)))
                Skip = "Run via Run-UpdateLastReturnCause-Docker.ps1";
        }
    }

    [DockerFact]
    public async Task LatestOnlyAndRollbackOnWarehouseOrLogFailure()
    {
        string sql = Environment.GetEnvironmentVariable(Variable)!;
        using SqlConnection db = new(sql);
        await db.OpenAsync();
        Assert.StartsWith("127.0.0.1,", db.DataSource);
        Assert.Equal(0, await db.ExecuteScalarAsync<int>("SELECT COUNT(*) FROM sys.databases WHERE database_id > 4"));
        foreach (string name in new[] { "Aban360", "Db70", "CustomerWarehouse", "140000" })
            await db.ExecuteAsync($"CREATE DATABASE [{name}]");

        AppUserManual user = new();
        await db.ExecuteAsync("""
            EXEC Aban360.sys.sp_executesql N'CREATE SCHEMA UserPool';
            CREATE TABLE Aban360.UserPool.userClaim(UserId uniqueidentifier, ClaimValue int, ClaimTypeId int, ValidTo datetime);
            INSERT Aban360.UserPool.userClaim VALUES (@UserId,140000,4,NULL);
            CREATE TABLE CustomerWarehouse.dbo.Clients(BillId varchar(20), ZoneId int, CustomerNumber int, ToDayJalali varchar(10));
            INSERT CustomerWarehouse.dbo.Clients VALUES ('123456789',140000,123,NULL),('123456789',130000,456,'1404/01/01'),
                ('987654321',130000,123,NULL),('999999999',140000,124,NULL),('999999999',140000,125,NULL);
            CREATE TABLE Db70.dbo.BillReturnCause(Id int, Code int, Title nvarchar(100), RemoveDateTime datetime, IsInList bit);
            INSERT Db70.dbo.BillReturnCause VALUES (2,20,N'قبلی',NULL,1),(3,30,N'جدید',NULL,1),(4,40,N'حذف',GETDATE(),1),(5,50,N'A',NULL,1),(6,50,N'B',NULL,1);
            CREATE TABLE [140000].dbo.members(town int,radif int,bill_id varchar(20));
            INSERT [140000].dbo.members VALUES (140000,123,'123456789');
            CREATE TABLE [140000].dbo.REPAIR(id int PRIMARY KEY,town int,radif int,[type] int,elat int,
                date_bed varchar(10),pri_date varchar(10),today_date varchar(10),pri_no int,today_no int,baha bigint);
            INSERT [140000].dbo.REPAIR
            SELECT id,140000,123,t,c,'1405/09/20','1405/08/01','1405/09/01',10,20,IIF(id=7,400,500)
            FROM (VALUES (7,5,2),(8,5,2),(9,4,1)) v(id,t,c);
            CREATE TABLE CustomerWarehouse.dbo.Bills(Id int PRIMARY KEY,ZoneId int,CustomerNumber int,TypeCode int,
                ReturnCauseId int,ReturnCauseTitle nvarchar(100),BillId varchar(20),RegisterDay varchar(10),
                PreviousDay varchar(10),NextDay varchar(10),PreviousNumber int,NextNumber int,SumItems bigint);
            INSERT CustomerWarehouse.dbo.Bills
                (Id,ZoneId,CustomerNumber,TypeCode,ReturnCauseId,ReturnCauseTitle,BillId,RegisterDay,
                 PreviousDay,NextDay,PreviousNumber,NextNumber,SumItems)
            SELECT id+100,town,radif,IIF([type]=4,3,5),elat,N'قبلی','123456789',date_bed,pri_date,today_date,pri_no,today_no,-baha
            FROM [140000].dbo.REPAIR;
            CREATE TABLE CustomerWarehouse.dbo.OpLog(UserId uniqueidentifier,DisplayName nvarchar(max),UserName nvarchar(max),
                Ip varchar(50),SystemInfo nvarchar(max),RegisterDateTime datetime2,Description nvarchar(max),Scope nvarchar(max));
            """, new { user.UserId });

        DefaultHttpContext http = new();
        http.Connection.RemoteIpAddress = System.Net.IPAddress.Loopback;
        http.Request.Headers["User-Agent"] = "Mozilla/5.0";
        ServiceCollection services = new();
        services.AddSingleton<IConfiguration>(new ConfigurationBuilder().AddInMemoryCollection(
            new Dictionary<string, string?> { ["ConnectionStrings:DefaultConnection"] = sql, ["ConnectionStrings:ReportConnection"] = sql }).Build());
        services.AddSingleton<IHttpContextAccessor>(new HttpContextAccessor { HttpContext = http });
        services.AddScoped<ICommonZoneService, CommonZoneService>();
        services.AddOldCalcPoolApplicationInjections();
        using ServiceProvider provider = services.BuildServiceProvider();
        IUpdateLastReturnCauseHandler handler = provider.GetRequiredService<IUpdateLastReturnCauseHandler>();
        UpdateLastReturnCauseInput input = new("123456789", 30);
        Task<UpdatedReturnCause> Run(UpdateLastReturnCauseInput value) => handler.Handle(value, user, CancellationToken.None);

        async Task Check(int cause, string title, int logs)
        {
            Assert.Equal(new[] { 2, cause, 1 }, (await db.QueryAsync<int>("SELECT elat FROM [140000].dbo.REPAIR ORDER BY id")).ToArray());
            Assert.Equal(new[] { 2, cause, 1 }, (await db.QueryAsync<int>("SELECT ReturnCauseId FROM CustomerWarehouse.dbo.Bills ORDER BY Id")).ToArray());
            Assert.Equal(title, await db.QuerySingleAsync<string>("SELECT ReturnCauseTitle FROM CustomerWarehouse.dbo.Bills WHERE Id=108"));
            Assert.Equal(logs, await db.ExecuteScalarAsync<int>("SELECT COUNT(*) FROM CustomerWarehouse.dbo.OpLog"));
        }

        await Assert.ThrowsAsync<ReturnedBillException>(() => Run(input with { BillId = "999999999" }));
        await Assert.ThrowsAsync<ReturnedBillException>(() => Run(input with { ReturnCauseCode = 40 }));
        await Assert.ThrowsAsync<ReturnedBillException>(() => Run(input with { ReturnCauseCode = 3 }));
        await Assert.ThrowsAsync<ReturnedBillException>(() => Run(input with { ReturnCauseCode = 50 }));
        await Assert.ThrowsAsync<ReturnedBillException>(() => Run(input with { BillId = "000000000" }));
        await Assert.ThrowsAsync<AccessZoneException>(() => Run(input with { BillId = "987654321" }));
        foreach ((string column, object changed, object original) in new (string, object, object)[]
        {
            ("ZoneId", 130000, 140000), ("CustomerNumber", 456, 123), ("BillId", "987654321", "123456789"),
            ("ReturnCauseId", 3, 2), ("ReturnCauseTitle", "مغایرت", "قبلی"),
            ("RegisterDay", "1405/09/21", "1405/09/20"), ("PreviousDay", "1405/08/02", "1405/08/01"),
            ("NextDay", "1405/09/02", "1405/09/01"), ("PreviousNumber", 11, 10),
            ("NextNumber", 21, 20), ("SumItems", -501, -500)
        })
        {
            string update = $"UPDATE CustomerWarehouse.dbo.Bills SET {column}=@value WHERE Id=108";
            await db.ExecuteAsync(update, new { value = changed });
            await Assert.ThrowsAsync<ReturnedBillException>(() => Run(input));
            await db.ExecuteAsync(update, new { value = original });
            await Check(2, "قبلی", 0);
        }

        // A newer conflicting row must block the operation even when the previous pair matches.
        await db.ExecuteAsync("""
            INSERT CustomerWarehouse.dbo.Bills
                (Id,ZoneId,CustomerNumber,TypeCode,ReturnCauseId,ReturnCauseTitle,BillId,RegisterDay,
                 PreviousDay,NextDay,PreviousNumber,NextNumber,SumItems)
            SELECT 110,ZoneId,CustomerNumber,TypeCode,ReturnCauseId,ReturnCauseTitle,BillId,'1405/09/21',PreviousDay,NextDay,PreviousNumber,NextNumber,SumItems
            FROM CustomerWarehouse.dbo.Bills WHERE Id=108
            """);
        Assert.Equal(110, await db.QuerySingleAsync<int>("""
            SELECT TOP (1) Id FROM CustomerWarehouse.dbo.Bills
            WHERE BillId='123456789' AND TypeCode=5 ORDER BY RegisterDay DESC, Id DESC
            """));
        Assert.Equal("1405/09/21", await db.QuerySingleAsync<string>("SELECT RegisterDay FROM CustomerWarehouse.dbo.Bills WHERE Id=110"));
        Assert.Equal("1405/09/20", await db.QuerySingleAsync<string>("SELECT date_bed FROM [140000].dbo.REPAIR WHERE id=8"));
        await Assert.ThrowsAsync<ReturnedBillException>(() => Run(input));
        await db.ExecuteAsync("UPDATE CustomerWarehouse.dbo.Bills SET RegisterDay='1405/09/20' WHERE Id=110");
        await Assert.ThrowsAsync<ReturnedBillException>(() => Run(input));
        await db.ExecuteAsync("DELETE CustomerWarehouse.dbo.Bills WHERE Id=110");
        await Check(2, "قبلی", 0);

        foreach (string table in new[] { "Bills", "OpLog" })
        {
            string condition = table == "Bills" ? "ReturnCauseId <> 3" : "UserId IS NULL";
            await db.ExecuteAsync($"ALTER TABLE CustomerWarehouse.dbo.{table} ADD CONSTRAINT FailWrite CHECK ({condition})");
            SqlException failure = await Assert.ThrowsAsync<SqlException>(() => Run(input));
            Assert.Equal(547, failure.Number);
            await Check(2, "قبلی", 0);
            await db.ExecuteAsync($"ALTER TABLE CustomerWarehouse.dbo.{table} DROP CONSTRAINT FailWrite");
        }

        Assert.Equal(new UpdatedReturnCause(8, 3, "جدید"), await Run(input));
        Assert.Equal(new UpdatedReturnCause(8, 3, "جدید"), await Run(input));
        await Check(3, "جدید", 1);
        await db.ExecuteAsync("UPDATE [140000].dbo.REPAIR SET [type]=3 WHERE id=8");
        Assert.Equal(new UpdatedReturnCause(8, 2, "قبلی"), await Run(input with { ReturnCauseCode = 20 }));
        await Check(2, "قبلی", 2);
    }
}
