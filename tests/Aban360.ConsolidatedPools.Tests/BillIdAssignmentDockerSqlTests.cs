using System.Data;
using Aban360.ClaimPool.Domain.Features.Request.Dto.Queries;
using Aban360.ClaimPool.Persistence.Extensions;
using Aban360.ClaimPool.Persistence.Features.Request.Commands.Implementations;
using Aban360.ClaimPool.Persistence.Features.Request.Queries.Contracts;
using Aban360.Common.BaseEntities;
using Aban360.Common.Db.Extensions;
using Aban360.Common.Exceptions;
using Aban360.Common.Extensions;
using Aban360.OldCalcPool.Persistence.Features.Processing.Queries.Contracts;
using Dapper;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

internal static class BillIdAssignmentDockerSqlTests
{
    internal static async Task RunAsync(string database)
    {
        await using SqlConnection connection = new(database);
        await connection.OpenAsync();
        using SqlTransaction transaction = connection.BeginTransaction(IsolationLevel.Serializable);
        // The entire fixture, including its legacy table definitions, is rolled back.
        await connection.ExecuteAsync("""
            ALTER TABLE [101].dbo.members ADD bill_id varchar(13) NULL;
            CREATE TABLE [101].dbo.moshtrak (Id int, town int, TrackingNumber int, radif int NULL, par_no varchar(11), sabt int);
            CREATE TABLE [101].dbo.kart (town int, par_no varchar(11), radif int);
            CREATE TABLE AbAndFazelab.dbo.Tracking (TrackID uniqueidentifier, TrackNumber int, BillID varchar(13), ZoneID int, ServiceGroup_FK int, Status int, IsConsiderd bit, DateAndTime datetime2);
            CREATE TABLE CustomerWarehouse.dbo.Clients (ZoneId int, CustomerNumber int, BillId varchar(13));
            CREATE TABLE Db70.dbo.T52 (C1 int, C3 int, C9 int, C10 int);
            INSERT Db70.dbo.T52 VALUES (101, 91, 1, 999999);
            INSERT AbAndFazelab.dbo.Tracking VALUES (NEWID(), 1234, NULL, 101, 1, 65, 0, SYSDATETIME());
            INSERT [101].dbo.moshtrak VALUES (1, 101, 1234, 0, '00000001234', 0);
            INSERT [101].dbo.kart VALUES (101, '00000001234', 0), (101, '00000001234', 42), (102, '00000001234', 0), (101, '00000001235', 0);
            UPDATE [101].dbo.variab SET radif = 6000 WHERE town = 101;
            """, transaction: transaction);

        ServiceCollection services = new();
        services.AddSingleton<IConfiguration>(new ConfigurationBuilder().AddInMemoryCollection(
            new Dictionary<string, string?> { ["ConnectionStrings:ReportConnection"] = database }).Build());
        services.AddCommonDbInjections();
        services.AddClaimPoolPersistenceInjections();
        using ServiceProvider provider = services.BuildServiceProvider();
        using IServiceScope scope = provider.CreateScope();
        IVariabService numbers = scope.ServiceProvider.GetRequiredService<IVariabService>();
        IT52QueryService zoneCodes = scope.ServiceProvider.GetRequiredService<IT52QueryService>();
        BillIdAssignmentStore store = new(connection, transaction);
        await store.AcquireAssignmentLock(CancellationToken.None);
        TrackingOutputDto tracking = await store.GetTracking(1234, CancellationToken.None);
        BillIdAssignmentStore.AssignmentRequest request = await store.GetRequest("101", 101, 1234, CancellationToken.None);
        transaction.Save("beforeAssignment");
        int radif = await numbers.GetAndRenewRadif(101, connection, transaction, CancellationToken.None);
        Assert.Equal(6000, radif);
        string code = await zoneCodes.GetForAssignment(new ZoneIdAndCustomerNumber(101, radif), connection, transaction, CancellationToken.None);
        Assert.Equal("091", code);
        string billId = TransactionIdGenerator.GenerateBillId(radif.ToString(), code);
        await store.EnsureAvailable("101", 101, radif, billId, 1234, CancellationToken.None);
        await store.Assign("101", tracking, request, radif, billId, CancellationToken.None);
        Task<int> Scalar(string sql) => connection.ExecuteScalarAsync<int>(sql, transaction: transaction);
        Assert.Equal(6001, await Scalar("SELECT radif FROM [101].dbo.variab WHERE town=101"));
        Assert.Equal(6000, await Scalar("SELECT radif FROM [101].dbo.moshtrak WHERE Id=1"));
        Assert.Equal(billId, await connection.ExecuteScalarAsync<string>("SELECT BillID FROM AbAndFazelab.dbo.Tracking WHERE TrackNumber=1234", transaction: transaction));
        Assert.Equal(1, await Scalar("SELECT COUNT(*) FROM [101].dbo.kart WHERE radif=6000 AND town=101 AND par_no='00000001234'"));
        Assert.Equal(1, await Scalar("SELECT COUNT(*) FROM [101].dbo.kart WHERE radif=42"));
        Assert.Equal(2, await Scalar("SELECT COUNT(*) FROM [101].dbo.kart WHERE radif=0"));
        await Assert.ThrowsAsync<InvalidTrackingException>(() => store.Assign("101", tracking, request, radif, billId, CancellationToken.None));
        transaction.Rollback("beforeAssignment");
        Assert.Equal(6000, await Scalar("SELECT radif FROM [101].dbo.variab WHERE town=101"));
        Assert.Equal(0, await Scalar("SELECT radif FROM [101].dbo.moshtrak WHERE Id=1"));
        Assert.Equal(1, await Scalar("SELECT COUNT(*) FROM AbAndFazelab.dbo.Tracking WHERE BillID IS NULL"));
        Assert.Equal(3, await Scalar("SELECT COUNT(*) FROM [101].dbo.kart WHERE radif=0"));
        await connection.ExecuteAsync("INSERT CustomerWarehouse.dbo.Clients VALUES (101, 6000, '0000000000001')", transaction: transaction);
        await Assert.ThrowsAsync<InvalidTrackingException>(() => store.EnsureAvailable("101", 101, 6000, billId, 1234, CancellationToken.None));
        transaction.Rollback();
        Console.WriteLine("PASS: BillId assignment reservation, T52 mapping, duplicate guards, kart isolation and rollback.");
    }
}
