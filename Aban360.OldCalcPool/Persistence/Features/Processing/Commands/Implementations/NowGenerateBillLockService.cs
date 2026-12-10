using Aban360.Common.Db.Dapper;
using Aban360.Common.Exceptions;
using Aban360.OldCalcPool.Domain.Features.Processing.Dto.Queries.Output;
using Aban360.OldCalcPool.Persistence.Features.Processing.Commands.Contracts;
using Dapper;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.Configuration;
using System.Data;
using System.Data.Common;
using System.Security.Cryptography;
using System.Text;

namespace Aban360.OldCalcPool.Persistence.Features.Processing.Commands.Implementations;

internal sealed class NowGenerateBillLockService(IConfiguration configuration)
    : AbstractBaseConnection(configuration), INowGenerateBillLockService
{
    public async Task<NowGenerateBillOutputDto> ExecuteAsync(string? billId,
        Func<IDbTransaction, Task<NowGenerateBillOutputDto>> issue, CancellationToken cancellationToken)
    {
        string normalizedBillId = (billId?.Trim() ?? string.Empty).ToUpperInvariant();
        string resource = $"NowGenerateBill:issue:{Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(normalizedBillId)))}";
        await using SqlConnection connection = CreateIssuanceConnection();
        await connection.OpenAsync(cancellationToken);
        await using DbTransaction transaction = await connection.BeginTransactionAsync(IsolationLevel.ReadUncommitted, cancellationToken);
        int result = await connection.QuerySingleAsync<int>(new CommandDefinition(GetLockSql(), new { resource },
            transaction, cancellationToken: cancellationToken));

        if (result == -1)
        {
            throw new IdempotentOperationInProgressException("درخواست صدور قبض برای این شناسه در حال پردازش است.");
        }

        if (result < 0)
        {
            cancellationToken.ThrowIfCancellationRequested();
            throw new InvalidOperationException($"Could not acquire the bill issuance lock (SQL result {result}).");
        }

        // The invoice writes use this transaction, so they cannot commit after losing the lock.
        NowGenerateBillOutputDto response = await issue(transaction);
        await transaction.CommitAsync(cancellationToken);
        return response;
    }

    private SqlConnection CreateIssuanceConnection()
    {
        SqlConnection connection = _sqlReportConnection;
        // Keep connections holding a lock from exhausting the pool used by quota and calculation queries.
        SqlConnectionStringBuilder options = new(connection.ConnectionString)
        {
            ApplicationName = "Aban360.NowGenerateBill"
        };
        connection.ConnectionString = options.ConnectionString;
        return connection;
    }

    private static string GetLockSql() => """
        DECLARE @Result int;
        EXEC @Result = [Atlas].sys.sp_getapplock
            @Resource = @resource, @LockMode = 'Exclusive', @LockOwner = 'Transaction', @LockTimeout = 0;
        SELECT @Result;
        """;
}
