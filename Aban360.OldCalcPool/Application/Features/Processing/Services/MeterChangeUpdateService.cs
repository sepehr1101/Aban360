using Aban360.Common.ApplicationUser;
using Aban360.Common.BaseEntities;
using Aban360.Common.Db.Dapper;
using Aban360.Common.Db.Services;
using Aban360.Common.Exceptions;
using Aban360.Common.Literals;
using Aban360.Common.Timing;
using Aban360.OldCalcPool.Domain.Features.Processing.Dto.Commands;
using Aban360.OldCalcPool.Persistence.Features.Processing.Commands.Implementations;
using Microsoft.AspNetCore.Http;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.Configuration;
using System.Data;
using System.Globalization;

namespace Aban360.OldCalcPool.Application.Features.Processing.Services;

public interface IMeterChangeUpdateService
{
    Task UpdateAsync(MeterChangeUpdateDto input, IAppUser appUser, CancellationToken cancellationToken);
}

internal sealed class MeterChangeUpdateService(
    ICommonMemberQueryService memberQueryService,
    ICommonZoneService zoneService,
    IHttpContextAccessor contextAccessor,
    IConfiguration configuration) : AbstractBaseConnection(configuration), IMeterChangeUpdateService
{
    public async Task UpdateAsync(MeterChangeUpdateDto input, IAppUser appUser, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(input.BillId))
            throw new InvalidBillIdException(ExceptionLiterals.InvalidBillId);
        if (string.IsNullOrWhiteSpace(input.BodySerial))
            throw new CustomValidationException("سریال بدنه کنتور الزامی است.");
        if (input.MeterNumber is null or < 0)
            throw new CustomValidationException("رقم تعویض کنتور باید عددی نامنفی باشد.");

        DateTime changeDate = PersianDateTimeParser.Parse(input.MeterChangeDateJalali, "00:00", "تاریخ تعویض کنتور");
        if (changeDate.Date > DateTime.Today)
            throw new InvalidDateException("تاریخ تعویض کنتور نباید بعد از تاریخ روز باشد.");
        PersianCalendar calendar = new();
        input.MeterChangeDateJalali = string.Create(CultureInfo.InvariantCulture,
            $"{calendar.GetYear(changeDate):0000}/{calendar.GetMonth(changeDate):00}/{calendar.GetDayOfMonth(changeDate):00}");

        cancellationToken.ThrowIfCancellationRequested();
        ZoneIdAndCustomerNumber? customer = await memberQueryService.Get(input.BillId);
        if (customer is null || customer.ZoneId <= 0)
            throw new InvalidBillIdException(ExceptionLiterals.InvalidBillId);
        await zoneService.IsUserInZone(appUser, customer.ZoneId);

        await using SqlConnection connection = _sqlReportConnection;
        await connection.OpenAsync(cancellationToken);
        using SqlTransaction transaction = connection.BeginTransaction(IsolationLevel.Serializable);
        await UpdateAndLogAsync(connection, transaction, customer, input, GetDbName(customer.ZoneId),
            contextAccessor, appUser, cancellationToken);
        cancellationToken.ThrowIfCancellationRequested();
        transaction.Commit();
    }

    private static async Task UpdateAndLogAsync(IDbConnection connection, IDbTransaction transaction,
        ZoneIdAndCustomerNumber customer, MeterChangeUpdateDto input, string dbName,
        IHttpContextAccessor contextAccessor, IAppUser appUser, CancellationToken cancellationToken)
    {
        MeterChangeUpdateCommandService command = new(connection, transaction);
        MeterChangeUpdateCommandService.PreviousMeterChange previous = await command.UpdateLatest(
            customer, input, dbName, cancellationToken);

        OpLogWithTransactionCommandService log = new(contextAccessor, connection, transaction);
        await log.Insert(
            $"ویرایش آخرین تعویض کنتور شناسه قبض {input.BillId}؛ تاریخ تعویض از {previous.ChangeDateJalali} به {input.MeterChangeDateJalali}، سریال بدنه از {previous.BodySerial} به {input.BodySerial}، رقم تعویض از {previous.MeterNumber} به {input.MeterNumber}",
            appUser);
    }
}
