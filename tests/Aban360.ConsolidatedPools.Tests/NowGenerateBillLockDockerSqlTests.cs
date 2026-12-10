using Aban360.Common.Exceptions;
using Aban360.OldCalcPool.Domain.Constants;
using Aban360.OldCalcPool.Domain.Features.Processing.Dto.Queries.Input;
using Aban360.OldCalcPool.Domain.Features.Processing.Dto.Queries.Output;
using Aban360.OldCalcPool.Persistence.Extensions;
using Aban360.OldCalcPool.Persistence.Features.Processing.Commands.Contracts;
using Dapper;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using System.Data;
using Xunit;

internal static class NowGenerateBillLockDockerSqlTests
{
    internal static async Task RunAsync(string database)
    {
        ServiceCollection services = new();
        services.AddSingleton<IConfiguration>(new ConfigurationBuilder().AddInMemoryCollection(
            new Dictionary<string, string?> { ["ConnectionStrings:ReportConnection"] = database }).Build());
        services.AddOldCalcPoolPersistenceInjections();
        await using ServiceProvider provider = services.BuildServiceProvider();
        await using AsyncServiceScope firstScope = provider.CreateAsyncScope();
        await using AsyncServiceScope secondScope = provider.CreateAsyncScope();
        INowGenerateBillLockService firstLock = firstScope.ServiceProvider.GetRequiredService<INowGenerateBillLockService>();
        INowGenerateBillLockService secondLock = secondScope.ServiceProvider.GetRequiredService<INowGenerateBillLockService>();
        INowGenerateBillRequestService requests = firstScope.ServiceProvider.GetRequiredService<INowGenerateBillRequestService>();

        using CancellationTokenSource deadline = new(TimeSpan.FromSeconds(20));
        CancellationToken token = deadline.Token;
        await using SqlConnection verification = new(database);
        await verification.ExecuteAsync("CREATE TABLE [Atlas].dbo.NowBillLockTest (BillId varchar(20) NOT NULL);");
        const string firstId = "1234567890123";
        const string secondId = "1234567890124";
        TaskCompletionSource entered = new(TaskCreationOptions.RunContinuationsAsynchronously);
        TaskCompletionSource finish = new(TaskCreationOptions.RunContinuationsAsynchronously);
        Task<NowGenerateBillOutputDto> first = firstLock.ExecuteAsync(firstId, async transaction =>
        {
            NowGenerateBillOutputDto response = await RecordAsync(firstId, transaction);
            entered.SetResult();
            await finish.Task.WaitAsync(token);
            return response;
        }, token);

        try
        {
            await Task.WhenAny(first, entered.Task).WaitAsync(token);
            if (first.IsCompleted)
            {
                await first;
            }

            await Assert.ThrowsAsync<IdempotentOperationInProgressException>(() =>
                secondLock.ExecuteAsync($" {firstId} ", transaction => RecordAsync(firstId, transaction), token));
            await secondLock.ExecuteAsync(secondId, transaction => RecordAsync(secondId, transaction), token);
            Assert.False(first.IsCompleted);
            Assert.Equal(1, await verification.ExecuteScalarAsync<int>(
                "SELECT COUNT(*) FROM [Atlas].dbo.NowGenerateBillRequest WHERE BillId = @BillId;", new { BillId = firstId }));
        }
        finally
        {
            finish.TrySetResult();
            await first;
        }

        await Assert.ThrowsAsync<InvalidOperationException>(() => secondLock.ExecuteAsync(firstId, async transaction =>
        {
            await InsertAsync(firstId, transaction);
            throw new InvalidOperationException("Simulated failure before commit.");
        }, token));
        await firstLock.ExecuteAsync(firstId, _ => Task.FromResult(new NowGenerateBillOutputDto("OK", 0)), token);
        Assert.Equal(1, await verification.ExecuteScalarAsync<int>(
            "SELECT COUNT(*) FROM [Atlas].dbo.NowBillLockTest WHERE BillId = @BillId;", new { BillId = firstId }));
        Assert.Equal(2, await verification.ExecuteScalarAsync<int>("SELECT COUNT(*) FROM [Atlas].dbo.NowBillLockTest;"));
        Console.WriteLine("PASS: /now SQL locks reject a concurrent duplicate before quota, allow distinct bills, and release after commit and rollback.");

        async Task<NowGenerateBillOutputDto> RecordAsync(string billId, IDbTransaction transaction)
        {
            Assert.Equal(NowGenerateBillErrorCodeEnum.Success, await requests.Register(new NowGenerateBillInputDto
            {
                BillId = billId, MobileNumber = "09123456789", CurrentMeterNumber = 100
            }, token));
            await InsertAsync(billId, transaction);
            return new NowGenerateBillOutputDto("OK", 0);
        }

        Task<int> InsertAsync(string billId, IDbTransaction transaction) =>
            transaction.Connection!.ExecuteAsync(new CommandDefinition(
                "INSERT INTO [Atlas].dbo.NowBillLockTest (BillId) VALUES (@BillId);",
                new { BillId = billId }, transaction, cancellationToken: token));
    }

}
