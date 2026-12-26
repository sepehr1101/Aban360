using Aban360.Common.Db.Dapper;
using Dapper;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.Configuration;

namespace Aban360.ClaimPool.Persistence.Features.Request;

public interface IBrokerSmsBatchStore
{
    Task<IEnumerable<int>> Find(string date, int status, int[] zones, CancellationToken token);
    Task<bool> Reserve(string date, int number, Guid trackId, int status, Guid userId, CancellationToken token);
    Task Complete(Guid trackId, string outcome);
}

internal sealed class BrokerSmsBatchStore(IConfiguration configuration)
    : AbstractBaseConnection(configuration), IBrokerSmsBatchStore
{
    public async Task<IEnumerable<int>> Find(string date, int status, int[] zones, CancellationToken token)
    {
        const string sql = """
            SELECT DISTINCT TrackNumber FROM AbAndFazelab.dbo.Tracking
            WHERE DateTimeJalali = @date AND Status = @status AND ZoneID IN @zones
            ORDER BY TrackNumber
            """;
        using SqlConnection connection = _sqlReportConnection;
        return await connection.QueryAsync<int>(new CommandDefinition(sql, new { date, status, zones }, cancellationToken: token));
    }

    public async Task<bool> Reserve(string date, int number, Guid trackId, int status, Guid userId, CancellationToken token)
    {
        // Commit before contacting the gateway. A timeout must not trigger a blind retry.
        const string sql = """
            INSERT dbo.BrokerSmsResend (ReferralDate, TrackNumber, TrackId, UserId, Outcome)
            SELECT @date, @number, @trackId, @userId, 'Pending'
            FROM (
                SELECT TOP (1) TrackID, Status, IsConsiderd, DateTimeJalali
                FROM AbAndFazelab.dbo.Tracking WHERE TrackNumber = @number
                ORDER BY DateAndTime DESC, TrackID DESC
            ) latest
            WHERE TrackID = @trackId AND Status = @status AND IsConsiderd = 0 AND DateTimeJalali = @date
              AND NOT EXISTS (
                  SELECT 1 FROM dbo.BrokerSmsResend WITH (UPDLOCK, HOLDLOCK)
                  WHERE ReferralDate = @date AND TrackNumber = @number
              );
            SELECT @@ROWCOUNT;
            """;
        using SqlConnection connection = _sqlConnection;
        return await connection.ExecuteScalarAsync<int>(new CommandDefinition(sql,
            new { date, number, trackId, status, userId }, cancellationToken: token)) == 1;
    }

    public async Task Complete(Guid trackId, string outcome)
    {
        using SqlConnection connection = _sqlConnection;
        await connection.ExecuteAsync("UPDATE dbo.BrokerSmsResend SET Outcome = @outcome WHERE TrackId = @trackId",
            new { trackId, outcome });
    }
}
