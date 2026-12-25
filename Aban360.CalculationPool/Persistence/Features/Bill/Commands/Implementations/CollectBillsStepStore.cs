using Aban360.Common.Exceptions;
using Aban360.CalculationPool.Domain.Features.Bill.Dtos.Commands;
using Aban360.Common.Db.Dapper;
using Dapper;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.Configuration;
using System.Data;

namespace Aban360.CalculationPool.Persistence.Features.Bill.Commands.Implementations;

public interface ICollectBillsStepStore
{
    Task<int> StartAsync(CollectBillsDetailInsertDto step, CancellationToken cancellationToken = default);
    Task FinishAsync(CollectBillsDetailUpdateDto step);
}

public sealed class CollectBillsStepStore(IConfiguration configuration) : AbstractBaseConnection(configuration), ICollectBillsStepStore
{
    public async Task<int> StartAsync(CollectBillsDetailInsertDto step, CancellationToken cancellationToken = default)
    {
        using SqlConnection connection = _sqlReportConnection;
        await connection.OpenAsync(cancellationToken);
        using SqlTransaction transaction = connection.BeginTransaction(IsolationLevel.ReadCommitted);
        // Serialize claims even when the log table has no unique index. Never repeat an
        // external operation whose previous outcome might be unknown.
        const string claim = """
            DECLARE @lockResult int;
            EXEC @lockResult = Atlas.sys.sp_getapplock @Resource = @Resource,
                @LockMode = 'Exclusive', @LockOwner = 'Transaction', @LockTimeout = 10000;
            IF @lockResult < 0 THROW 51000, 'Could not acquire CollectBills step lock.', 1;
            SELECT Id, StepId, FinishDateTime, Description, FileName FROM Atlas.dbo.CollectBillsDetail
            WHERE GroupingId = @GroupingId;
            """;
        List<CollectBillsStepClaim> claims = (await connection.QueryAsync<CollectBillsStepClaim>(new CommandDefinition(claim,
            new { Resource = $"CollectBills:{step.GroupingId:N}", step.GroupingId },
            transaction, cancellationToken: cancellationToken))).ToList();
        if (!CollectBillsStepClaimPolicy.CanStart(step, claims))
            throw new IdempotentOperationInProgressException("ارسال قبوض این تاریخ یا مرحله قبلاً ثبت شده است؛ پیش از ارسال مجدد وضعیت ارسال را بررسی کنید.");

        cancellationToken.ThrowIfCancellationRequested();
        CollectBillsDetailCommandService commands = new(connection, transaction);
        int id = await commands.Insert(step);
        transaction.Commit();
        return id;
    }

    public async Task FinishAsync(CollectBillsDetailUpdateDto step)
    {
        using SqlConnection connection = _sqlReportConnection;
        await connection.OpenAsync();
        using SqlTransaction transaction = connection.BeginTransaction(IsolationLevel.ReadCommitted);
        CollectBillsDetailCommandService commands = new(connection, transaction);
        await commands.Update(step);
        transaction.Commit();
    }
}


