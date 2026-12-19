using Aban360.Common.BaseEntities;
using Aban360.Common.Exceptions;
using Aban360.Common.Timing;
using Aban360.OldCalcPool.Domain.Features.Processing.Dto.Commands;
using Dapper;
using System.Data;

namespace Aban360.OldCalcPool.Persistence.Features.Processing.Commands.Implementations;

public sealed class MeterChangeUpdateCommandService(IDbConnection connection, IDbTransaction transaction)
{
    public sealed class PreviousMeterChange
    {
        public long Id { get; set; }
        public int? MeterNumber { get; set; }
        public string? BodySerial { get; set; }
        public string? ChangeDateJalali { get; set; }
        public string? RegisterDateJalali { get; set; }
        public int? ChangeCauseId { get; set; }
    }

    public async Task<PreviousMeterChange> UpdateLatest(
        ZoneIdAndCustomerNumber customer, MeterChangeUpdateDto input, string dbName, CancellationToken cancellationToken)
    {
        // Use the same latest-record ordering as taviz history, and hold the lock
        // through the transaction so another edit cannot change the selected row.
        string regionalSql = $"""
            SELECT TOP (1) ID, serial AS BodySerial, taviz_no AS MeterNumber,
                   taviz_date AS ChangeDateJalali, date_sabt AS RegisterDateJalali, elat AS ChangeCauseId
            FROM [{dbName}].dbo.taviz WITH (UPDLOCK, HOLDLOCK)
            WHERE town = @ZoneId AND radif = @CustomerNumber
            ORDER BY taviz_date DESC, ID DESC;
            """;
        PreviousMeterChange? previous = await connection.QuerySingleOrDefaultAsync<PreviousMeterChange>(
            new CommandDefinition(regionalSql, customer, transaction, cancellationToken: cancellationToken));
        if (previous is null)
            throw new CustomValidationException("برای این مشترک تعویض کنتور ثبت نشده است.");

        DateTime changeDate = PersianDateTimeParser.Parse(input.MeterChangeDateJalali, "00:00", "تاریخ تعویض کنتور");
        DateTime registerDate = PersianDateTimeParser.Parse(previous.RegisterDateJalali?.Trim(), "00:00", "تاریخ ثبت اولیه تعویض کنتور");
        if (changeDate.Date > registerDate.Date)
            throw new InvalidDateException("تاریخ تعویض کنتور نباید بعد از تاریخ ثبت اولیه آن باشد.");

        string regionalUpdateSql = $"""
            UPDATE t
            SET serial = @BodySerial, taviz_no = @MeterNumber, taviz_date = @MeterChangeDateJalali
            FROM [{dbName}].dbo.taviz t
            WHERE t.town = @ZoneId AND t.radif = @CustomerNumber AND t.ID = @Id
              AND NOT EXISTS
              (
                  SELECT 1 FROM [{dbName}].dbo.taviz other WITH (UPDLOCK, HOLDLOCK)
                  WHERE other.town = t.town AND other.radif = t.radif AND other.ID <> t.ID
                    AND (other.taviz_date > @MeterChangeDateJalali
                         OR (other.taviz_date = @MeterChangeDateJalali AND other.ID > t.ID))
              );
            """;
        int regionalCount = await connection.ExecuteAsync(new CommandDefinition(regionalUpdateSql, new
        {
            customer.ZoneId, customer.CustomerNumber, previous.Id, input.BodySerial, input.MeterNumber,
            input.MeterChangeDateJalali
        }, transaction, cancellationToken: cancellationToken));
        if (regionalCount != 1)
            throw new CustomValidationException("ویرایش آخرین تعویض کنتور انجام نشد؛ تاریخ جدید نباید ترتیب سوابق تعویض را تغییر دهد.");

        // Do not guess which warehouse row to edit if the previous values do not identify
        // exactly one copy. Any missing or ambiguous match rolls back the entire operation.
        const string warehouseSql = """
            UPDATE CustomerWarehouse.dbo.MeterChange
            SET BodySerial = @BodySerial, MeterNumber = @MeterNumber, ChangeDateJalali = @MeterChangeDateJalali
            WHERE ZoneId = @ZoneId AND CustomerNumber = @CustomerNumber
              AND (ChangeDateJalali = @ChangeDateJalali OR (ChangeDateJalali IS NULL AND @ChangeDateJalali IS NULL))
              AND (RegisterDateJalali = @RegisterDateJalali OR (RegisterDateJalali IS NULL AND @RegisterDateJalali IS NULL))
              AND (ChangeCauseId = @ChangeCauseId OR (ChangeCauseId IS NULL AND @ChangeCauseId IS NULL))
              AND (MeterNumber = @OldMeterNumber OR (MeterNumber IS NULL AND @OldMeterNumber IS NULL))
              AND (TRIM(BodySerial) = TRIM(@OldBodySerial) OR (BodySerial IS NULL AND @OldBodySerial IS NULL));
            """;
        int warehouseCount = await connection.ExecuteAsync(new CommandDefinition(warehouseSql, new
        {
            customer.ZoneId, customer.CustomerNumber, input.BodySerial, input.MeterNumber, input.MeterChangeDateJalali,
            previous.ChangeDateJalali, previous.RegisterDateJalali, previous.ChangeCauseId,
            OldMeterNumber = previous.MeterNumber, OldBodySerial = previous.BodySerial
        }, transaction, cancellationToken: cancellationToken));
        if (warehouseCount != 1)
            throw new CustomValidationException("رکورد متناظر تعویض کنتور در اطلاعات مرکزی یکتا نیست یا یافت نشد.");

        // Change pri_date only when it is still the zero-reading baseline established by replacement.
        // Never reset an actual reading, consumption or counter state.
        string counterSql = $"""
            UPDATE [{dbName}].dbo.contor
            SET taviz_no = @MeterNumber, taviz_date = @MeterChangeDateJalali,
                pri_date = CASE WHEN pri_date = @ChangeDateJalali AND pri_no = 0 AND old_vas = 2
                                THEN @MeterChangeDateJalali ELSE pri_date END
            WHERE town = @ZoneId AND radif = @CustomerNumber AND taviz_date = @ChangeDateJalali;
            """;
        int counterCount = await connection.ExecuteAsync(new CommandDefinition(counterSql, new
        {
            customer.ZoneId, customer.CustomerNumber, input.MeterNumber, input.MeterChangeDateJalali,
            previous.ChangeDateJalali
        }, transaction, cancellationToken: cancellationToken));
        if (counterCount != 1)
            throw new CustomValidationException("اطلاعات آخرین تعویض کنتور در جدول قرائت مطابقت ندارد.");

        return previous;
    }
}
