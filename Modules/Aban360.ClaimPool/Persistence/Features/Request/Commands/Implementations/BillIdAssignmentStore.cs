using Aban360.ClaimPool.Domain.Features.Request.Dto.Queries;
using Aban360.Common.Exceptions;
using Aban360.Common.Literals;
using Dapper;
using System.Data;

namespace Aban360.ClaimPool.Persistence.Features.Request.Commands.Implementations;

// Used only by the assignment workflow. All reads and writes share its serializable transaction.
public sealed class BillIdAssignmentStore(IDbConnection connection, IDbTransaction transaction)
{
    public async Task AcquireAssignmentLock(CancellationToken cancellationToken)
    {
        const string sql = """
            DECLARE @result int;
            EXEC @result = sys.sp_getapplock @Resource = N'Aban360:SetBillId',
                @LockMode = 'Exclusive', @LockOwner = 'Transaction', @LockTimeout = 15000;
            SELECT @result;
            """;
        int result = await connection.QuerySingleAsync<int>(new CommandDefinition(sql, transaction: transaction, cancellationToken: cancellationToken));
        if (result < 0)
            throw new InvalidTrackingException("تخصیص ردیف دیگری در حال انجام است. لطفاً دوباره تلاش کنید.");
    }

    public async Task<TrackingOutputDto> GetTracking(int trackNumber, CancellationToken cancellationToken)
    {
        const string sql = """
            SELECT t.TrackID AS TrackId, t.TrackNumber, t.BillID AS BillId, t.ZoneID AS ZoneId,
                   t.ServiceGroup_FK AS ServiceGroupId, t.Status AS StatusId
            FROM AbAndFazelab.dbo.Tracking t WITH (UPDLOCK, HOLDLOCK)
            WHERE t.TrackNumber = @trackNumber AND t.IsConsiderd = 0
              AND (SELECT COUNT_BIG(*) FROM AbAndFazelab.dbo.Tracking activeRow WITH (UPDLOCK, HOLDLOCK)
                   WHERE activeRow.TrackNumber = t.TrackNumber AND activeRow.IsConsiderd = 0) = 1
              AND NOT EXISTS (SELECT 1 FROM AbAndFazelab.dbo.Tracking newer WITH (UPDLOCK, HOLDLOCK)
                              WHERE newer.TrackNumber = t.TrackNumber AND newer.DateAndTime > t.DateAndTime);
            """;
        TrackingOutputDto[] rows = (await connection.QueryAsync<TrackingOutputDto>(new CommandDefinition(sql, new { trackNumber }, transaction, cancellationToken: cancellationToken))).ToArray();
        if (rows.Length != 1)
            throw new InvalidTrackingException(ExceptionLiterals.InvalidTrackNumber);
        return rows[0];
    }

    public async Task<AssignmentRequest> GetRequest(string dbName, int zoneId, int trackNumber, CancellationToken cancellationToken)
    {
        string sql = $"""
            SELECT Id, town AS ZoneId, TrackingNumber AS TrackNumber, radif AS CustomerNumber,
                   par_no AS StringTrackNumber, sabt AS RegistrationState
            FROM [{dbName}].dbo.moshtrak WITH (UPDLOCK, HOLDLOCK)
            WHERE town = @zoneId AND TrackingNumber = @trackNumber;
            """;
        AssignmentRequest[] rows = (await connection.QueryAsync<AssignmentRequest>(new CommandDefinition(sql, new { zoneId, trackNumber }, transaction, cancellationToken: cancellationToken))).ToArray();
        if (rows.Length != 1)
            throw new InvalidTrackingException(ExceptionLiterals.NotFoundMoshtrak);
        return rows[0];
    }

    public async Task EnsureAvailable(string dbName, int zoneId, int customerNumber, string billId, int trackNumber, CancellationToken cancellationToken)
    {
        string sql = $"""
            SELECT CASE WHEN EXISTS (SELECT 1 FROM [{dbName}].dbo.members WITH (UPDLOCK, HOLDLOCK)
                                    WHERE (town = @zoneId AND radif = @customerNumber) OR bill_id IN (@billId, @paddedBillId))
                           OR EXISTS (SELECT 1 FROM [{dbName}].dbo.moshtrak WITH (UPDLOCK, HOLDLOCK)
                                      WHERE town = @zoneId AND radif = @customerNumber AND (TrackingNumber IS NULL OR TrackingNumber <> @trackNumber))
                           OR EXISTS (SELECT 1 FROM AbAndFazelab.dbo.Tracking WITH (UPDLOCK, HOLDLOCK)
                                      WHERE BillID IN (@billId, @paddedBillId))
                           OR EXISTS (SELECT 1 FROM CustomerWarehouse.dbo.Clients WITH (UPDLOCK, HOLDLOCK)
                                      WHERE BillId IN (@billId, @paddedBillId) OR (ZoneId = @zoneId AND CustomerNumber = @customerNumber))
                        THEN 1 ELSE 0 END;
            """;
        int exists = await connection.QuerySingleAsync<int>(new CommandDefinition(sql, new { zoneId, customerNumber, billId, paddedBillId = billId.PadLeft(13, '0'), trackNumber }, transaction, cancellationToken: cancellationToken));
        if (exists != 0)
            throw new InvalidTrackingException("ردیف یا شناسه قبض تولیدشده قبلاً تخصیص یافته است.");
    }

    public async Task Assign(string dbName, TrackingOutputDto tracking, AssignmentRequest request, int customerNumber, string billId, CancellationToken cancellationToken)
    {
        const string trackingSql = """
            UPDATE AbAndFazelab.dbo.Tracking SET BillID = @billId
            WHERE TrackID = @TrackId AND TrackNumber = @TrackNumber AND ZoneID = @ZoneId
              AND IsConsiderd = 0 AND Status = @StatusId AND ServiceGroup_FK = @ServiceGroupId
              AND NULLIF(LTRIM(RTRIM(BillID)), '') IS NULL;
            SELECT @@ROWCOUNT;
            """;
        int trackingCount = await connection.QuerySingleAsync<int>(new CommandDefinition(trackingSql,
            new { billId, tracking.TrackId, tracking.TrackNumber, tracking.ZoneId, tracking.StatusId, tracking.ServiceGroupId }, transaction, cancellationToken: cancellationToken));
        if (trackingCount != 1)
            throw new InvalidTrackingException(ExceptionLiterals.CantSetBillIdDuplicate);

        string requestSql = $"""
            UPDATE [{dbName}].dbo.moshtrak SET radif = @customerNumber
            WHERE Id = @Id AND town = @ZoneId AND TrackingNumber = @TrackNumber
              AND sabt = 0 AND (radif = 0 OR radif IS NULL);
            SELECT @@ROWCOUNT;
            """;
        int requestCount = await connection.QuerySingleAsync<int>(new CommandDefinition(requestSql,
            new { customerNumber, request.Id, request.ZoneId, request.TrackNumber }, transaction, cancellationToken: cancellationToken));
        if (requestCount != 1)
            throw new InvalidTrackingException("امکان تخصیص ردیف به پرونده وجود ندارد.");

        string kartSql = $"""
            UPDATE [{dbName}].dbo.kart SET radif = @customerNumber
            WHERE town = @ZoneId AND par_no = @StringTrackNumber AND radif = 0;
            """;
        await connection.ExecuteAsync(new CommandDefinition(kartSql,
            new { customerNumber, request.ZoneId, request.StringTrackNumber }, transaction, cancellationToken: cancellationToken));
    }

    public sealed class AssignmentRequest
    {
        public int Id { get; set; }
        public int ZoneId { get; set; }
        public int TrackNumber { get; set; }
        public int? CustomerNumber { get; set; }
        public string? StringTrackNumber { get; set; }
        public int? RegistrationState { get; set; }
    }
}
