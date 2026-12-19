using System.Data;
using System.Reflection;
using Aban360.Api.Controllers.V1.OldCalcPool.Processing;
using Aban360.Common.ApplicationUser;
using Aban360.Common.BaseEntities;
using Aban360.Common.Db.Services;
using Aban360.Common.Exceptions;
using Aban360.OldCalcPool.Application.Features.Processing.Services;
using Aban360.OldCalcPool.Domain.Features.Processing.Dto.Commands;
using Aban360.OldCalcPool.Persistence.Features.Processing.Commands.Implementations;
using Dapper;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Data.SqlClient;
using Xunit;

public sealed class MeterChangeUpdateTests
{
    private static readonly ZoneIdAndCustomerNumber Customer = new(131302, 123);
    private static MeterChangeUpdateDto Input => new() { BillId = "12345630218", BodySerial = "NEW-002", MeterNumber = 0, MeterChangeDateJalali = "1405/08/02" };

    [Fact]
    public void UpdateRoutePreservesExistingRoutes()
    {
        Type controller = typeof(MeterChangeController);
        Assert.Equal("v1/meter-change", controller.GetCustomAttribute<RouteAttribute>()!.Template);
        foreach ((string method, string route) in new[]
        {
            (nameof(MeterChangeController.AddMeterChange), "add"),
            (nameof(MeterChangeController.GetMeterChange), "get"),
            (nameof(MeterChangeController.UpdateMeterChange), "update")
        })
        {
            MethodInfo action = controller.GetMethod(method)!;
            Assert.NotNull(action.GetCustomAttribute<HttpPostAttribute>());
            Assert.Equal(route, action.GetCustomAttribute<RouteAttribute>()!.Template);
        }
    }

    [Theory]
    [InlineData(true, 1, 1, 1, 4)]
    [InlineData(false, 1, 1, 1, 1)]
    [InlineData(true, 0, 1, 1, 2)]
    [InlineData(true, 1, 0, 1, 3)]
    [InlineData(true, 1, 2, 1, 3)]
    [InlineData(true, 1, 1, 0, 4)]
    public async Task OnlyLatestRowAndMatchingCopiesAreUpdated(bool exists, int regional, int warehouse, int counter, int commands)
    {
        SqlRecording recording = new()
        {
            ReaderRows = _ => PreviousRow(exists),
            AffectedRows = sql => sql.Contains("dbo.taviz") ? regional : sql.Contains("dbo.MeterChange") ? warehouse : counter
        };
        using RecordingConnection connection = recording.Connection;
        connection.Open();
        using IDbTransaction transaction = connection.BeginTransaction(IsolationLevel.Serializable);
        MeterChangeUpdateCommandService service = new(connection, transaction);

        if (exists && regional == 1 && warehouse == 1 && counter == 1)
        {
            MeterChangeUpdateCommandService.PreviousMeterChange previous = await service.UpdateLatest(Customer, Input, "131302", default);
            Assert.Equal(17L, previous.Id);
            Assert.Equal(150, previous.MeterNumber);
            Assert.Equal("OLD-001", previous.BodySerial);
            Assert.Equal("1405/08/01", previous.ChangeDateJalali);
            Assert.Equal("1405/08/03", previous.RegisterDateJalali);
        }
        else
            await Assert.ThrowsAsync<CustomValidationException>(() => service.UpdateLatest(Customer, Input, "131302", default));

        Assert.Equal(commands, recording.Commands.Count);
        Assert.All(recording.Commands, captured => Assert.True(captured.SameTransaction));
        Assert.Contains("ORDER BY taviz_date DESC, ID DESC", recording.Commands[0].Sql);
        Assert.Contains("UPDLOCK, HOLDLOCK", recording.Commands[0].Sql);
        if (commands > 1)
        {
            Assert.Contains("SET serial = @BodySerial, taviz_no = @MeterNumber, taviz_date = @MeterChangeDateJalali", recording.Commands[1].Sql);
            Assert.Contains("NOT EXISTS", recording.Commands[1].Sql);
            Assert.DoesNotContain("date_sabt =", recording.Commands[1].Sql);
            Assert.Equal(17L, recording.Commands[1].Parameters["Id"]);
            Assert.Equal(0, recording.Commands[1].Parameters["MeterNumber"]);
            Assert.Equal(Input.MeterChangeDateJalali, recording.Commands[1].Parameters["MeterChangeDateJalali"]);
        }
        if (commands > 2)
        {
            Assert.Contains("SET BodySerial = @BodySerial, MeterNumber = @MeterNumber, ChangeDateJalali = @MeterChangeDateJalali", recording.Commands[2].Sql);
            Assert.Equal("1405/08/03", recording.Commands[2].Parameters["RegisterDateJalali"]);
            Assert.Equal("1405/08/01", recording.Commands[2].Parameters["ChangeDateJalali"]);
            Assert.Equal(Input.MeterChangeDateJalali, recording.Commands[2].Parameters["MeterChangeDateJalali"]);
            Assert.Equal("OLD-001", recording.Commands[2].Parameters["OldBodySerial"]);
            Assert.Equal(150, recording.Commands[2].Parameters["OldMeterNumber"]);
        }
        if (commands > 3)
        {
            Assert.Contains("SET taviz_no = @MeterNumber, taviz_date = @MeterChangeDateJalali", recording.Commands[3].Sql);
            Assert.Contains("pri_date = CASE WHEN pri_date = @ChangeDateJalali AND pri_no = 0 AND old_vas = 2", recording.Commands[3].Sql);
            Assert.DoesNotContain("SET pri_no", recording.Commands[3].Sql);
            Assert.DoesNotContain("masraf", recording.Commands[3].Sql);
            Assert.Equal("1405/08/01", recording.Commands[3].Parameters["ChangeDateJalali"]);
            Assert.Equal(Input.MeterChangeDateJalali, recording.Commands[3].Parameters["MeterChangeDateJalali"]);
        }
    }

    [Theory]
    [InlineData("", "serial", 0)]
    [InlineData("12345630218", "", 0)]
    [InlineData("12345630218", "serial", null)]
    [InlineData("12345630218", "serial", -1)]
    public async Task InvalidInputFailsBeforeCustomerLookup(string billId, string bodySerial, int? number)
    {
        IMeterChangeUpdateService service = CreateService(
            (method, _) => throw new InvalidOperationException(method.Name),
            (method, _) => throw new InvalidOperationException(method.Name));
        await Assert.ThrowsAnyAsync<Aban360.Common.Exceptions.BaseException>(() =>
            service.UpdateAsync(new() { BillId = billId, BodySerial = bodySerial, MeterNumber = number, MeterChangeDateJalali = Input.MeterChangeDateJalali }, null!, default));
    }

    [Theory]
    [InlineData("")]
    [InlineData("1405/13/01")]
    [InlineData("1405/08/31")]
    [InlineData("1405/8/01")]
    [InlineData("1500/01/01")]
    public async Task InvalidChangeDateFailsBeforeCustomerLookup(string date)
    {
        IMeterChangeUpdateService service = CreateService(
            (method, _) => throw new InvalidOperationException(method.Name),
            (method, _) => throw new InvalidOperationException(method.Name));
        MeterChangeUpdateDto input = Input;
        input.MeterChangeDateJalali = date;
        await Assert.ThrowsAsync<InvalidDateException>(() => service.UpdateAsync(input, null!, default));
    }

    [Fact]
    public async Task HistoricalDateCanBeEditedAndPersianDigitsAreNormalized()
    {
        MeterChangeUpdateDto input = Input;
        input.MeterChangeDateJalali = "۱۴۰۰/۰۱/۰۲";
        IMeterChangeUpdateService service = CreateService(
            (_, _) =>
            {
                Assert.Equal("1400/01/02", input.MeterChangeDateJalali);
                return Task.FromResult<ZoneIdAndCustomerNumber?>(Customer);
            },
            (_, _) => throw new AccessZoneException("denied"));
        await Assert.ThrowsAsync<AccessZoneException>(() => service.UpdateAsync(input, null!, default));
    }

    [Theory]
    [InlineData("1405/08/02", "1405/08/03", true)]
    [InlineData("1405/08/03", "1405/08/03", true)]
    [InlineData("1405/08/04", "1405/08/03", false)]
    [InlineData("1405/08/02", null, false)]
    [InlineData("1405/08/02", "1405/13/01", false)]
    public async Task ChangeDateCannotExceedOriginalRegistrationDate(string changeDate, string? registerDate, bool allowed)
    {
        SqlRecording recording = new() { ReaderRows = _ => PreviousRow(true, registerDate) };
        using RecordingConnection connection = recording.Connection;
        connection.Open();
        using IDbTransaction transaction = connection.BeginTransaction(IsolationLevel.Serializable);
        MeterChangeUpdateCommandService service = new(connection, transaction);
        MeterChangeUpdateDto input = Input;
        input.MeterChangeDateJalali = changeDate;

        if (allowed)
        {
            await service.UpdateLatest(Customer, input, "131302", default);
            Assert.Equal(4, recording.Commands.Count);
        }
        else
        {
            await Assert.ThrowsAsync<InvalidDateException>(() => service.UpdateLatest(Customer, input, "131302", default));
            Assert.Single(recording.Commands);
        }
    }

    [Fact]
    public async Task ZoneAccessDeniedBeforeOpeningSqlConnection()
    {
        IMeterChangeUpdateService service = CreateService(
            (_, _) => Task.FromResult<ZoneIdAndCustomerNumber?>(Customer),
            (_, _) => throw new AccessZoneException("denied"));
        await Assert.ThrowsAsync<AccessZoneException>(() => service.UpdateAsync(Input, null!, default));
    }

    private static IMeterChangeUpdateService CreateService(Func<MethodInfo, object?[], object?> member, Func<MethodInfo, object?[], object?> zone)
    {
        Type type = typeof(IMeterChangeUpdateService).Assembly.GetTypes().Single(t => t.Name == "MeterChangeUpdateService");
        return (IMeterChangeUpdateService)Activator.CreateInstance(type,
            ScopeDependencyProxy.For(typeof(ICommonMemberQueryService), member),
            ScopeDependencyProxy.For(typeof(ICommonZoneService), zone),
            new HttpContextAccessor(), new ConfigurationBuilder().Build())!;
    }

    private static DataTable PreviousRow(bool exists, string? registerDate = "1405/08/03")
    {
        DataTable table = new();
        table.Columns.Add("Id", typeof(int));
        table.Columns.Add("BodySerial", typeof(string));
        table.Columns.Add("MeterNumber", typeof(int));
        table.Columns.Add("ChangeDateJalali", typeof(string));
        table.Columns.Add("RegisterDateJalali", typeof(string));
        table.Columns.Add("ChangeCauseId", typeof(int));
        if (exists) table.Rows.Add(17, "OLD-001", 150, "1405/08/01", (object?)registerDate ?? DBNull.Value, 2);
        return table;
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task OpLogUsesSameTransactionAndOriginalValues(bool success)
    {
        SqlRecording recording = new()
        {
            ReaderRows = _ => PreviousRow(true),
            AffectedRows = sql => !success && sql.Contains("dbo.contor") ? 0 : 1
        };
        using RecordingConnection connection = recording.Connection;
        connection.Open();
        using IDbTransaction transaction = connection.BeginTransaction(IsolationLevel.Serializable);
        DefaultHttpContext http = new();
        http.Connection.RemoteIpAddress = System.Net.IPAddress.Loopback;
        http.Request.Headers.UserAgent = "Mozilla/5.0";
        HttpContextAccessor context = new() { HttpContext = http };

        Type type = typeof(IMeterChangeUpdateService).Assembly.GetTypes().Single(t => t.Name == "MeterChangeUpdateService");
        MethodInfo execute = type.GetMethod("UpdateAndLogAsync", BindingFlags.Static | BindingFlags.NonPublic)!;
        Task operation = (Task)execute.Invoke(null, [connection, transaction, Customer, Input, "131302", context, new TestUser(), CancellationToken.None])!;
        if (!success)
        {
            await Assert.ThrowsAsync<CustomValidationException>(() => operation);
            Assert.Equal(4, recording.Commands.Count);
            return;
        }

        await operation;
        Assert.Equal(5, recording.Commands.Count);
        Assert.All(recording.Commands, row => Assert.True(row.SameTransaction));
        Assert.Contains("CustomerWarehouse.dbo.OpLog", recording.Commands[4].Sql);
        string description = Assert.IsType<string>(recording.Commands[4].Parameters["Description"]);
        Assert.Contains(Input.BillId, description);
        Assert.Contains("OLD-001", description);
        Assert.Contains("NEW-002", description);
        Assert.Contains("150", description);
        Assert.Contains("1405/08/01", description);
        Assert.Contains(Input.MeterChangeDateJalali, description);
    }

    private sealed class TestUser : IAppUser
    {
        public Guid UserId { get; } = Guid.NewGuid();
        public string Username => "test";
        public string FullName => "Test User";
        public ICollection<string> Roles => [];
        public bool IsAdmin => false;
    }

    [OldCalcSqlTheory]
    [InlineData(false, false, false)]
    [InlineData(false, true, false)]
    [InlineData(true, false, false)]
    [InlineData(false, false, true)]
    public async Task SqlPreservesHistoryAndRollsBackOnConflict(bool missingCounter, bool hasReading, bool reordersHistory)
    {
        // Capture production SQL and parameters; redirect database names only to owned fixture tables.
        MeterChangeUpdateDto input = Input;
        if (reordersHistory) input.MeterChangeDateJalali = "1405/07/30";
        SqlRecording recording = new() { ReaderRows = _ => PreviousRow(true) };
        using (RecordingConnection fake = recording.Connection)
        {
            fake.Open();
            using IDbTransaction transaction = fake.BeginTransaction();
            await new MeterChangeUpdateCommandService(fake, transaction).UpdateLatest(Customer, input, "131302", default);
        }

        SqlConnectionStringBuilder server = new(Environment.GetEnvironmentVariable(OldCalcSqlTheoryAttribute.ConnectionVariable)!)
        {
            InitialCatalog = "master", Pooling = false
        };
        await using SqlConnection db = new(server.ConnectionString);
        await db.OpenAsync();
        string database = "Aban360MeterChangeTest_" + Guid.NewGuid().ToString("N");
        await db.ExecuteAsync($"CREATE DATABASE [{database}]");
        try
        {
            db.ChangeDatabase(database);
            await db.ExecuteAsync("""
                CREATE TABLE dbo.taviz (ID int PRIMARY KEY, town int, radif int, serial nvarchar(40), taviz_no int,
                    taviz_date varchar(10), date_sabt varchar(10), elat int, operator int);
                INSERT dbo.taviz VALUES
                    (16,131302,123,'OTHER',100,'1405/08/01','1405/08/02',2,5),
                    (17,131302,123,'OLD-001',150,'1405/08/01','1405/08/03',2,5),
                    (18,131302,456,'OTHER-CUSTOMER',180,'1405/09/01','1405/09/02',3,5);
                CREATE TABLE dbo.MeterChange (ZoneId int, CustomerNumber int, BodySerial nvarchar(40), MeterNumber int,
                    ChangeDateJalali varchar(10), RegisterDateJalali varchar(10), ChangeCauseId int);
                INSERT dbo.MeterChange SELECT town,radif,serial,taviz_no,taviz_date,date_sabt,elat FROM dbo.taviz;
                CREATE TABLE dbo.contor (town int, radif int, taviz_date varchar(10), taviz_no int, pri_no int, pri_date varchar(10), old_vas int, masraf int);
                INSERT dbo.contor VALUES (131302,123,'1405/08/01',150,0,'1405/08/01',2,0);
                """);
            if (hasReading) await db.ExecuteAsync("UPDATE dbo.contor SET pri_no=200, pri_date='1405/08/10', old_vas=0, masraf=50");
            if (missingCounter) await db.ExecuteAsync("DELETE dbo.contor");

            string Redirect(string sql) => sql.Replace("[131302]", $"[{database}]").Replace("CustomerWarehouse.dbo.", $"[{database}].dbo.");
            using (SqlTransaction transaction = db.BeginTransaction(IsolationLevel.Serializable))
            {
                (string Sql, Dictionary<string, object> Parameters, bool SameTransaction) select = recording.Commands[0];
                long selectedId = (await db.QuerySingleAsync<MeterChangeUpdateCommandService.PreviousMeterChange>(
                    Redirect(select.Sql), new DynamicParameters(select.Parameters), transaction)).Id;
                Assert.Equal(17, selectedId);
                foreach ((string Sql, Dictionary<string, object> Parameters, bool SameTransaction) command in recording.Commands.Skip(1))
                {
                    int count = await db.ExecuteAsync(Redirect(command.Sql), new DynamicParameters(command.Parameters), transaction);
                    if (reordersHistory)
                    {
                        Assert.Equal(0, count);
                        break;
                    }
                    Assert.Equal(missingCounter && command.Sql.Contains("dbo.contor") ? 0 : 1, count);
                }
                if (!missingCounter && !reordersHistory) transaction.Commit();
            }

            bool rollback = missingCounter || reordersHistory;
            Assert.Equal(new[] { "OTHER", rollback ? "OLD-001" : "NEW-002", "OTHER-CUSTOMER" },
                (await db.QueryAsync<string>("SELECT serial FROM dbo.taviz ORDER BY ID")).ToArray());
            Assert.Equal(rollback ? 150 : 0, await db.ExecuteScalarAsync<int>("SELECT taviz_no FROM dbo.taviz WHERE ID=17"));
            Assert.Equal("1405/08/03", await db.ExecuteScalarAsync<string>("SELECT date_sabt FROM dbo.taviz WHERE ID=17"));
            Assert.Equal(rollback ? "1405/08/01" : input.MeterChangeDateJalali, await db.ExecuteScalarAsync<string>("SELECT taviz_date FROM dbo.taviz WHERE ID=17"));
            Assert.Equal("1405/08/01", await db.ExecuteScalarAsync<string>("SELECT taviz_date FROM dbo.taviz WHERE ID=16"));
            Assert.Equal(rollback ? 150 : 0, await db.ExecuteScalarAsync<int>("SELECT MeterNumber FROM dbo.MeterChange WHERE CustomerNumber=123 AND RegisterDateJalali='1405/08/03'"));
            Assert.Equal(rollback ? "1405/08/01" : input.MeterChangeDateJalali, await db.ExecuteScalarAsync<string>("SELECT ChangeDateJalali FROM dbo.MeterChange WHERE CustomerNumber=123 AND RegisterDateJalali='1405/08/03'"));
            if (!missingCounter)
            {
                Assert.Equal(rollback ? 150 : 0, await db.ExecuteScalarAsync<int>("SELECT taviz_no FROM dbo.contor"));
                Assert.Equal(rollback ? "1405/08/01" : input.MeterChangeDateJalali, await db.ExecuteScalarAsync<string>("SELECT taviz_date FROM dbo.contor"));
                Assert.Equal(hasReading ? 200 : 0, await db.ExecuteScalarAsync<int>("SELECT pri_no FROM dbo.contor"));
                Assert.Equal(hasReading ? "1405/08/10" : rollback ? "1405/08/01" : input.MeterChangeDateJalali, await db.ExecuteScalarAsync<string>("SELECT pri_date FROM dbo.contor"));
                Assert.Equal(hasReading ? 50 : 0, await db.ExecuteScalarAsync<int>("SELECT masraf FROM dbo.contor"));
            }
        }
        finally
        {
            db.ChangeDatabase("master");
            await db.ExecuteAsync($"DROP DATABASE [{database}]");
        }
    }
}
