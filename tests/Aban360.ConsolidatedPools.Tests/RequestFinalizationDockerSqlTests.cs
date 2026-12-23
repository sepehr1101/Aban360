using System.Data;
using Aban360.ClaimPool.Domain.Constants;
using Aban360.ClaimPool.Domain.Features.Request.Dto.Commands;
using Aban360.ClaimPool.Domain.Features.Request.Dto.Queries;
using Aban360.ClaimPool.Persistence.Features.Request.Commands.Implementations;
using Aban360.Common.Exceptions;
using Dapper;
using Microsoft.Data.SqlClient;
using Xunit;

internal static class RequestFinalizationDockerSqlTests
{
    internal static async Task RunAsync(string database)
    {
        await using SqlConnection connection = new(database);
        await connection.OpenAsync();
        Guid firstTrackId = Guid.NewGuid();
        Guid staleTrackId = Guid.NewGuid();
        Guid retryTrackId = Guid.NewGuid();
        Guid pricingTrackId = Guid.NewGuid();
        int confirmedStatus = (int)TrackingStatusEnum.AmountIsConfirmed;
        using (SqlTransaction setup = connection.BeginTransaction())
        {
            await connection.ExecuteAsync("""
                CREATE TABLE dbo.moshtrak (Id int PRIMARY KEY, town int, TrackingNumber int, sabt int, date_sabt varchar(10), sharh nvarchar(200));
                CREATE TABLE dbo.kart (town int, par_no varchar(11), jam_ha bigint);
                CREATE TABLE dbo.ghest (town int, par_no varchar(11), pard bigint);
                CREATE TABLE AbAndFazelab.dbo.Tracking (TrackID uniqueidentifier PRIMARY KEY, TrackNumber int, Status int, IsConsiderd bit, DateAndTime datetime2);
                CREATE INDEX IX_TestTrackingNumberDate ON AbAndFazelab.dbo.Tracking (TrackNumber, DateAndTime DESC);
                INSERT dbo.moshtrak (Id, town, TrackingNumber, sabt) VALUES (1, 101, 100, 0), (2, 101, 200, 0), (3, 101, 300, 0);
                INSERT AbAndFazelab.dbo.Tracking VALUES
                    (@firstTrackId, 100, @confirmedStatus, 0, '2026-01-01'),
                    (@staleTrackId, 200, @confirmedStatus, 0, '2026-01-01'),
                    (NEWID(), 200, 90, 0, '2026-01-02'),
                    (@retryTrackId, 300, @confirmedStatus, 0, '2026-01-01'),
                    (@pricingTrackId, 400, 60, 0, '2026-01-01');
                """, new { firstTrackId, staleTrackId, retryTrackId, pricingTrackId, confirmedStatus }, setup);
            setup.Commit();
        }

        try
        {
            // Confirmations must use the current committed payable, not an earlier read,
            // and must isolate identically numbered requests in another town.
            using (SqlTransaction totals = connection.BeginTransaction(IsolationLevel.Serializable))
            {
                TrackingOutputDto financial = Snapshot(100, firstTrackId);
                financial.StringTrackNumber = "00000000100";
                TrackingCommandService tracking = new(connection, totals);
                await tracking.EnsureLatestAsync(financial);
                KartCommandService kart = new(connection, totals);
                await connection.ExecuteAsync("""
                    INSERT dbo.kart VALUES (101,'00000000100',3000000000),(101,'00000000100',-500),
                        (102,'00000000100',12345);
                    INSERT dbo.ghest VALUES (101,'00000000100',2999999499),(102,'00000000100',12345);
                    """, transaction: totals);
                await Assert.ThrowsAsync<InvalidTrackingException>(() => kart.ValidateRequestInstallmentsAsync(financial, connection.Database));
                await connection.ExecuteAsync("UPDATE dbo.ghest SET pard=2999999500 WHERE town=101", transaction: totals);
                await kart.ValidateRequestInstallmentsAsync(financial, connection.Database);
                await connection.ExecuteAsync("DELETE dbo.ghest WHERE town=101", transaction: totals);
                await Assert.ThrowsAsync<InvalidTrackingException>(() => kart.ValidateRequestInstallmentsAsync(financial, connection.Database));
                totals.Rollback();
            }

            // Both callers start with the same previously read, valid snapshot.
            TrackingOutputDto first = Snapshot(100, firstTrackId);
            await using SqlConnection concurrentConnection = new(database);
            await concurrentConnection.OpenAsync();
            // A writer that fetched status 60 before confirmation loses its right to edit
            // once the confirming transaction commits a new workflow event.
            TrackingOutputDto pricing = Snapshot(400, pricingTrackId) with { StatusId = 60 };
            using (SqlTransaction confirmation = connection.BeginTransaction(IsolationLevel.Serializable))
            using (SqlTransaction editing = concurrentConnection.BeginTransaction(IsolationLevel.Serializable))
            {
                TrackingCommandService confirmationTracking = new(connection, confirmation);
                await confirmationTracking.MarkLatestForFinalizationAsync(pricing);
                Task staleEdit = new TrackingCommandService(concurrentConnection, editing).EnsureLatestAsync(pricing);
                await Task.Delay(150);
                Assert.False(staleEdit.IsCompleted);
                await connection.ExecuteAsync("""
                    INSERT AbAndFazelab.dbo.Tracking VALUES (NEWID(),400,75,0,'2026-01-02')
                    """, transaction: confirmation);
                confirmation.Commit();
                await Assert.ThrowsAsync<InvalidTrackingException>(() => staleEdit);
                editing.Rollback();
            }

            using (SqlTransaction winner = connection.BeginTransaction(IsolationLevel.Serializable))
            using (SqlTransaction duplicate = concurrentConnection.BeginTransaction(IsolationLevel.Serializable))
            {
                await ClaimAsync(connection, winner, 1, first);
                MoshtrakCommandService duplicateCommand = new(concurrentConnection, duplicate);
                Task secondAttempt = duplicateCommand.RegisterForFinalizationAsync(new(1, true, "duplicate"), connection.Database, 100, 101);
                await Task.Delay(150);
                bool waitedForWinner = !secondAttempt.IsCompleted;
                winner.Commit();
                await Assert.ThrowsAsync<InvalidTrackingException>(() => secondAttempt);
                Assert.True(waitedForWinner);
                duplicate.Rollback();
            }
            Assert.Equal(1, await RegistrationState(1));
            Assert.Equal("finalized", await connection.ExecuteScalarAsync<string>("SELECT sharh FROM dbo.moshtrak WHERE Id=1"));
            Assert.Equal(1, await ConsideredState(100));

            // A newer tracking event invalidates the previously fetched snapshot.
            using (SqlTransaction stale = connection.BeginTransaction(IsolationLevel.Serializable))
            {
                await Assert.ThrowsAsync<InvalidTrackingException>(() => new TrackingCommandService(connection, stale).EnsureLatestAsync(Snapshot(200, staleTrackId)));
                await Assert.ThrowsAsync<InvalidTrackingException>(() => ClaimAsync(connection, stale, 2, Snapshot(200, staleTrackId)));
                stale.Rollback();
            }
            Assert.Equal(0, await RegistrationState(2));
            Assert.Equal(0, await connection.ExecuteScalarAsync<int>("SELECT CONVERT(int, IsConsiderd) FROM AbAndFazelab.dbo.Tracking WHERE TrackNumber=200 AND Status=90"));
            Assert.Equal(0, await connection.ExecuteScalarAsync<int>("SELECT CONVERT(int, IsConsiderd) FROM AbAndFazelab.dbo.Tracking WHERE TrackID=@staleTrackId", new { staleTrackId }));

            // Disposing without commit rolls back both guards and permits a retry.
            TrackingOutputDto retry = Snapshot(300, retryTrackId);
            using (SqlTransaction failed = connection.BeginTransaction(IsolationLevel.Serializable))
            {
                await ClaimAsync(connection, failed, 3, retry);
            }
            Assert.Equal(0, await RegistrationState(3));
            Assert.Equal(0, await ConsideredState(300));
            using (SqlTransaction wrongZone = connection.BeginTransaction(IsolationLevel.Serializable))
            {
                MoshtrakCommandService command = new(connection, wrongZone);
                await Assert.ThrowsAsync<InvalidTrackingException>(() => command.RegisterForFinalizationAsync(new(3, true, "wrong zone"), connection.Database, 300, 102));
                wrongZone.Rollback();
            }
            using (SqlTransaction valid = connection.BeginTransaction(IsolationLevel.Serializable))
            {
                await ClaimAsync(connection, valid, 3, retry);
                valid.Commit();
            }
            Assert.Equal(1, await RegistrationState(3));
            Assert.Equal(1, await ConsideredState(300));
        }
        finally
        {
            await connection.ExecuteAsync("DROP TABLE AbAndFazelab.dbo.Tracking; DROP TABLE dbo.moshtrak; DROP TABLE dbo.kart; DROP TABLE dbo.ghest;");
        }

        TrackingOutputDto Snapshot(int trackNumber, Guid trackId) => new()
        {
            TrackId = trackId, TrackNumber = trackNumber, ZoneId = 101, StatusId = confirmedStatus
        };
        async Task ClaimAsync(SqlConnection sql, SqlTransaction transaction, int id, TrackingOutputDto snapshot)
        {
            MoshtrakCommandService request = new(sql, transaction);
            TrackingCommandService tracking = new(sql, transaction);
            await request.RegisterForFinalizationAsync(new(id, true, "finalized"), sql.Database, snapshot.TrackNumber, snapshot.ZoneId);
            await tracking.MarkLatestForFinalizationAsync(snapshot);
        }
        Task<int> RegistrationState(int id) => connection.ExecuteScalarAsync<int>("SELECT sabt FROM dbo.moshtrak WHERE Id=@id", new { id });
        Task<int> ConsideredState(int trackNumber) => connection.ExecuteScalarAsync<int>(
            "SELECT CONVERT(int, IsConsiderd) FROM AbAndFazelab.dbo.Tracking WHERE TrackNumber=@trackNumber", new { trackNumber });
    }
}
