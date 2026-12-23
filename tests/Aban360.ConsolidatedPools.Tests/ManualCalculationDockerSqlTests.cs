using Aban360.ClaimPool.Domain.Features.Request.Dto.Commands;
using Aban360.ClaimPool.Persistence.Features.Request.Commands.Implementations;
using Aban360.ClaimPool.Persistence.Features.Request.Queries.Implementations;
using Aban360.Common.Exceptions;
using Aban360.Common.Extensions;
using Aban360.Common.Literals;
using Dapper;
using Microsoft.Data.SqlClient;
using System.Data;
using Xunit;

internal static class ManualCalculationDockerSqlTests
{
    internal static async Task RunAsync(string database)
    {
        const string track = "00000000123";
        const string otherTrack = "00000000124";
        const string billId = "5562853516313";
        await using SqlConnection connection = new(database);
        await connection.OpenAsync();
        using SqlTransaction transaction = connection.BeginTransaction(IsolationLevel.Serializable);
        await connection.ExecuteAsync("""
            CREATE TABLE dbo.kart (id int PRIMARY KEY, town int, par_no varchar(11), serial int, pard bigint, jam_ha bigint);
            CREATE TABLE dbo.ghest (town int, par_no varchar(11), no_gest int, pard bigint, sh_ghabs1 varchar(20), sh_pard1 varchar(20));
            INSERT dbo.kart VALUES (1,7,@track,10000,3500,3000),(2,7,@otherTrack,10000,5000,5000),
                (3,8,@track,10000,6000,6000),(4,7,@track,0,7000,7000),(5,7,@track,10000,-2000,-2000);
            INSERT dbo.ghest VALUES (7,@track,0,12000,@billId,'old'),(7,@otherTrack,0,5000,@billId,'other'),
                (8,@track,0,6000,@billId,'other-zone');
            """, new { track, otherTrack, billId }, transaction);

        KartCommandService kart = new(connection, transaction);
        GhestCommandService ghest = new(connection, transaction);
        string dbName = connection.Database;
        foreach (int wrongId in new[] { 2, 3, 4, 99 })
            await Assert.ThrowsAsync<InvalidTrackingException>(() => kart.RemoveManualItemAsync(wrongId, 10000, 7, track, dbName));
        Assert.Equal(5, await connection.ExecuteScalarAsync<int>("SELECT COUNT(*) FROM dbo.kart", transaction: transaction));

        async Task AssertPayable(long expected)
        {
            Assert.Equal(expected, await connection.ExecuteScalarAsync<long>("SELECT pard FROM dbo.ghest WHERE town=7 AND par_no=@track AND no_gest=0", new { track }, transaction));
            Assert.Equal(expected < 0 ? "" : TransactionIdGenerator.GeneratePaymentId(expected, billId, $"{CommonLiterals.BranchPayIdUniqueCode}00"),
                await connection.ExecuteScalarAsync<string>("SELECT sh_pard1 FROM dbo.ghest WHERE town=7 AND par_no=@track AND no_gest=0", new { track }, transaction));
        }

        long removed = await kart.RemoveManualItemAsync(1, 10000, 7, track, dbName);
        Assert.Equal(3000L, removed);
        await ghest.UpdateManualAmountAsync(new(track, -removed), 7, dbName);
        await AssertPayable(9000);
        await Assert.ThrowsAsync<InvalidTrackingException>(() => kart.RemoveManualItemAsync(1, 10000, 7, track, dbName));
        await AssertPayable(9000);

        await ghest.UpdateManualAmountAsync(new(track, -9000), 7, dbName);
        await AssertPayable(0);
        await ghest.UpdateManualAmountAsync(new(track, -3000), 7, dbName);
        await AssertPayable(-3000);
        await ghest.UpdateManualAmountAsync(new(track, 15000), 7, dbName);
        await AssertPayable(12000);
        Assert.Equal(11000L, await connection.ExecuteScalarAsync<long>("SELECT SUM(pard) FROM dbo.ghest WHERE town=8 OR par_no=@otherTrack", new { otherTrack }, transaction));

        await connection.ExecuteAsync("INSERT dbo.ghest VALUES (7,@track,1,4000,@billId,'other-installment')", new { track, billId }, transaction);
        transaction.Save("beforeManualEdit");
        long negativeItem = await kart.RemoveManualItemAsync(5, 10000, 7, track, dbName);
        Assert.Equal(-2000L, negativeItem);
        await Assert.ThrowsAsync<InvalidInstallmentException>(() => ghest.UpdateManualAmountAsync(new(track, -negativeItem), 7, dbName));
        transaction.Rollback("beforeManualEdit");
        Assert.Equal(1, await connection.ExecuteScalarAsync<int>("SELECT COUNT(*) FROM dbo.kart WHERE id=5", transaction: transaction));
        await AssertPayable(12000);
        Assert.Equal(4000L, await connection.ExecuteScalarAsync<long>("SELECT pard FROM dbo.ghest WHERE town=7 AND par_no=@track AND no_gest=1", new { track }, transaction));
        transaction.Rollback();
    }
}
