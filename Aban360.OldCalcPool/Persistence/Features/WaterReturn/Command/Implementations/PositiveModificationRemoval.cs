using Aban360.Common.Exceptions;
using Aban360.OldCalcPool.Domain.Constants;
using Aban360.OldCalcPool.Domain.Features.Processing.Dto.Queries.Input;
using Aban360.OldCalcPool.Persistence.Features.Processing.Commands.Implementations;
using Aban360.OldCalcPools.Domain.Features.WaterReturn.Dto.Commands;
using Aban360.OldCalcPools.Domain.Features.WaterReturn.Dto.Queries;
using Aban360.OldCalcPools.Persistence.Features.WaterReturn.Command.Implementations;
using Dapper;
using System.Data;

namespace Aban360.OldCalcPool.Persistence.Features.WaterReturn.Command.Implementations;

public sealed class PositiveModificationRemoval(IDbConnection connection, IDbTransaction transaction)
{
    public async Task<int> Remove(RepairGetDto repair, string billId, string dbName, CancellationToken token)
    {
        int zone = (int)repair.Town;
        int customer = (int)repair.Radif;
        int minutes = (int)repair.JalaseNo;
        WaterReturnDebt debt = new(repair.Type, repair.Elat, repair.Baha);
        if (!debt.IsPositiveModification)
            throw new ReturnedBillException("رکورد انتخاب‌شده اصلاح مثبت نیست.");
        int bill = await LockMatchingBill(repair, billId, dbName, token);
        HRepairCommandService archive = new(connection, transaction);
        int historyId = await archive.Insert(new HRepairByRepairIdInsertDto(repair.Id, zone, customer, minutes), dbName);
        RepairCommandService repairs = new(connection, transaction);
        await repairs.Delete(new RepairByInfoDeleteDto(repair.Id, zone, customer), dbName);
        BillCommandService bills = new(connection, transaction);
        await bills.Delete(new BillRemoveByIdDto(bill, zone, customer));

        var parameters = new { minutes, zone, customer, amount = debt.OnRemoval, billId };
        async Task<int> Execute(string sql) => await connection.ExecuteScalarAsync<int>(
            new CommandDefinition(sql + "; SELECT @@ROWCOUNT;", parameters, transaction, cancellationToken: token));

        if (await Execute("""
            UPDATE CustomerWarehouse.dbo.WaterDebt SET Debt = Debt + @amount
            WHERE TRIM(BillId) = @billId AND Debt IS NOT NULL
            """) != 1 || await Execute($"""
            UPDATE [{dbName}].dbo.members SET bed_bes = bed_bes + @amount
            WHERE town = @zone AND radif = @customer AND TRIM(bill_id) = @billId AND bed_bes IS NOT NULL
            """) != 1)
            throw new ReturnedBillException("به‌روزرسانی مانده اصلاح مثبت در ناحیه و رایاب انجام نشد.");

        if (minutes > 0 && await Execute("""
            UPDATE Atlas.dbo.autoback SET IsDeleted = 1
            WHERE jalase_no = @minutes AND town = @zone AND radif = @customer
              AND IsConfirmed = 1 AND ISNULL(IsDeleted, 0) = 0
              AND (TransactionKind = 3 OR (TransactionKind IS NULL AND [type] = 4 AND elat = 1))
            """) != 3)
            throw new ReturnedBillException("اطلاعات صورت‌جلسه اصلاح مثبت کامل نیست یا قبلاً حذف شده است.");
        return historyId;
    }

    private async Task<int> LockMatchingBill(RepairGetDto repair, string billId, string dbName, CancellationToken token)
    {
        string sql = $"""
            SELECT TOP (2) b.Id
            FROM [{dbName}].dbo.REPAIR r WITH (UPDLOCK, HOLDLOCK)
            JOIN CustomerWarehouse.dbo.Bills b WITH (UPDLOCK, HOLDLOCK)
              ON b.ZoneId = r.town AND b.CustomerNumber = r.radif
             AND b.RegisterDay = r.date_bed COLLATE Persian_100_CI_AI
             AND b.PreviousDay = r.pri_date COLLATE Persian_100_CI_AI
             AND b.NextDay = r.today_date COLLATE Persian_100_CI_AI
             AND b.PreviousNumber = r.pri_no AND b.NextNumber = r.today_no
             AND b.SumItems = r.baha
            WHERE r.id = @Id AND r.town = @Town AND r.radif = @Radif
              AND r.[type] = '4' AND r.elat = 1 AND r.baha = @Baha
              AND r.jalase_no = @JalaseNo AND r.date_bed = @DateBed
              AND b.TypeCode = 3 AND b.BillId = @billId
            """;
        int[] ids = (await connection.QueryAsync<int>(new CommandDefinition(sql,
            new { repair.Id, repair.Town, repair.Radif, repair.Baha, repair.JalaseNo, repair.DateBed, billId },
            transaction, cancellationToken: token))).ToArray();
        if (ids.Length != 1)
            throw new ReturnedBillException("برای اصلاح مثبت انتخاب‌شده، یک رکورد یکتا و منطبق در ناحیه و کاردکس پیدا نشد.");
        return ids[0];
    }
}
