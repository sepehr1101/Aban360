using Aban360.Common.ApplicationUser;
using Aban360.Common.Db.Dapper;
using Aban360.Common.Db.Services;
using Aban360.Common.Exceptions;
using Dapper;
using Microsoft.AspNetCore.Http;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.Configuration;

namespace Aban360.OldCalcPool.Application.Features.WaterReturn.Handlers.Commands.Implementations;

public sealed record UpdateLastReturnCauseInput(string BillId, int ReturnCauseCode);

public sealed record UpdatedReturnCause(int Id, int ReturnCauseId, string ReturnCauseTitle);

public interface IUpdateLastReturnCauseHandler
{
    Task<UpdatedReturnCause> Handle(UpdateLastReturnCauseInput input, IAppUser user, CancellationToken token);
}

internal sealed class UpdateLastReturnCauseHandler(IConfiguration configuration, ICommonZoneService zones,
    IHttpContextAccessor context) : AbstractBaseConnection(configuration), IUpdateLastReturnCauseHandler
{
    public async Task<UpdatedReturnCause> Handle(UpdateLastReturnCauseInput input, IAppUser user, CancellationToken token)
    {
        if (input is null || string.IsNullOrWhiteSpace(input.BillId) || input.ReturnCauseCode <= 0)
            throw new ReturnedBillException("شناسه قبض و کد علت جدید برگشتی را بررسی کنید.");

        string billId = input.BillId.Trim();
        using SqlConnection connection = _sqlReportConnection;
        await connection.OpenAsync(token);
        using SqlTransaction transaction = connection.BeginTransaction();
        CommandDefinition Command(string sql, object parameters) =>
            new(sql, parameters, transaction, cancellationToken: token);

        (int ZoneId, int CustomerNumber)[] customers = (await connection.QueryAsync<(int, int)>(Command("""
            SELECT TOP (2) ZoneId, CustomerNumber
            FROM CustomerWarehouse.dbo.Clients WITH (HOLDLOCK)
            WHERE BillId = @billId AND ToDayJalali IS NULL
            """, new { billId }))).ToArray();
        if (customers.Length != 1)
            throw new ReturnedBillException("برای شناسه قبض، یک پرونده جاری و یکتا پیدا نشد.");

        (int zoneId, int customerNumber) = customers[0];
        await zones.IsUserInZone(user, zoneId);
        string db = GetDbName(zoneId);

        (int Id, string Title)[] causes = (await connection.QueryAsync<(int, string)>(Command("""
            SELECT TOP (2) Id, Title FROM Db70.dbo.BillReturnCause WITH (HOLDLOCK)
            WHERE Code = @ReturnCauseCode AND RemoveDateTime IS NULL AND IsInList = 1
            """, input))).ToArray();
        if (causes.Length != 1 || string.IsNullOrWhiteSpace(causes[0].Title))
            throw new ReturnedBillException("کد علت برگشتی معتبر یا یکتا نیست.");
        (int causeId, string title) = causes[0];

        // REPAIR uses 3 for manual and 5 for system returns. Bills stores both as TypeCode 5.
        // Select each latest row before comparing details. Never fall back to an older matching pair.
        Match? match = await connection.QuerySingleOrDefaultAsync<Match>(Command($"""
            WITH Regional AS (
                SELECT TOP (1) id, town, radif, date_bed, pri_date, today_date, pri_no, today_no, baha, elat,
                       COUNT(*) OVER (PARTITION BY date_bed, pri_date, today_date, pri_no, today_no, baha, elat) AS MatchCount
                FROM [{db}].dbo.REPAIR WITH (UPDLOCK, HOLDLOCK)
                WHERE town = @zoneId AND radif = @customerNumber AND [type] IN ('3','5')
                ORDER BY date_bed DESC, id DESC
            ), Warehouse AS (
                SELECT TOP (1) Id, ZoneId, CustomerNumber, BillId, RegisterDay, PreviousDay, NextDay, PreviousNumber, NextNumber,
                       SumItems, ReturnCauseId, ReturnCauseTitle,
                       COUNT(*) OVER (PARTITION BY RegisterDay, PreviousDay, NextDay, PreviousNumber, NextNumber,
                                                   SumItems, ReturnCauseId) AS MatchCount
                FROM CustomerWarehouse.dbo.Bills WITH (UPDLOCK, HOLDLOCK)
                WHERE ZoneId = @zoneId AND CustomerNumber = @customerNumber AND TypeCode = 5
                ORDER BY RegisterDay DESC, Id DESC
            )
            SELECT r.id RegionalId, w.Id WarehouseId, r.elat PreviousId, w.ReturnCauseTitle PreviousTitle
            FROM Regional r CROSS JOIN Warehouse w
            JOIN Db70.dbo.BillReturnCause oldCause WITH (HOLDLOCK) ON oldCause.Id = r.elat
            WHERE w.ZoneId = r.town AND w.CustomerNumber = r.radif AND w.BillId = @billId
              AND r.MatchCount = 1 AND w.MatchCount = 1
              AND w.Id = (SELECT TOP (1) Id FROM CustomerWarehouse.dbo.Bills WITH (UPDLOCK, HOLDLOCK)
                          WHERE BillId = @billId AND TypeCode = 5 ORDER BY RegisterDay DESC, Id DESC)
              AND w.ReturnCauseId = r.elat
              AND TRIM(w.ReturnCauseTitle) = TRIM(oldCause.Title) COLLATE Persian_100_CI_AI
              AND w.RegisterDay = r.date_bed COLLATE Persian_100_CI_AI
              AND w.PreviousDay = r.pri_date COLLATE Persian_100_CI_AI
              AND w.NextDay = r.today_date COLLATE Persian_100_CI_AI
              AND w.PreviousNumber = r.pri_no AND w.NextNumber = r.today_no AND w.SumItems = -r.baha
              AND EXISTS (SELECT 1 FROM [{db}].dbo.members WITH (HOLDLOCK)
                          WHERE town = @zoneId AND radif = @customerNumber AND TRIM(bill_id) = @billId)
            """, new { zoneId, customerNumber, billId }));
        if (match is null)
            throw new ReturnedBillException("آخرین برگشتی در ناحیه و رایاب پیدا نشد، یکتا نیست یا اطلاعات آن مغایرت دارد. ویرایش انجام نشد.");

        UpdatedReturnCause result = new(match.RegionalId, causeId, title);
        if (match.PreviousId == causeId && match.PreviousTitle == title)
            return result;

        var parameters = new { zoneId, customerNumber, billId, causeId, title, match.RegionalId, match.WarehouseId, match.PreviousId };
        int regional = await connection.ExecuteScalarAsync<int>(Command($"""
            UPDATE [{db}].dbo.REPAIR SET elat = @causeId
            WHERE id = @RegionalId AND town = @zoneId AND radif = @customerNumber
              AND [type] IN ('3','5') AND elat = @PreviousId;
            SELECT @@ROWCOUNT;
            """, parameters));
        int warehouse = await connection.ExecuteScalarAsync<int>(Command("""
            UPDATE CustomerWarehouse.dbo.Bills SET ReturnCauseId = @causeId, ReturnCauseTitle = @title
            WHERE Id = @WarehouseId AND ZoneId = @zoneId AND CustomerNumber = @customerNumber
              AND BillId = @billId AND TypeCode = 5 AND ReturnCauseId = @PreviousId;
            SELECT @@ROWCOUNT;
            """, parameters));
        if (regional != 1 || warehouse != 1)
            throw new ReturnedBillException("ویرایش علت برگشتی انجام نشد.");

        OpLogWithTransactionCommandService log = new(context, connection, transaction);
        await log.Insert($"ویرایش علت برگشتی شناسه قبض {billId}، رکورد ناحیه {match.RegionalId}، رایاب {match.WarehouseId} از {match.PreviousId} به {causeId} ({title})، کد {input.ReturnCauseCode}", user);
        token.ThrowIfCancellationRequested();
        transaction.Commit();
        return result;
    }

    private sealed class Match
    {
        public int RegionalId { get; set; }
        public int WarehouseId { get; set; }
        public int PreviousId { get; set; }
        public string? PreviousTitle { get; set; }
    }
}
