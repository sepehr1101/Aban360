using System.Data;
using Aban360.Api.Controllers.V1.LocationPool.MainHierarchy;
using Aban360.Common.Exceptions;
using Aban360.LocationPool.Application.Features.MainHierarchy.Services;
using Aban360.LocationPool.Domain.Features.MainHierarchy.Dto.Commands;
using Aban360.MeterPool.Application.Features.Reading.Handlers.Queries.Contracts;
using Aban360.UserPool.Persistence.Contexts.Implementation;
using Microsoft.EntityFrameworkCore;
using Xunit;

public sealed class ReadingBoundTransactionTests
{
    [Theory]
    [InlineData("update-bound")]
    [InlineData("create-block")]
    [InlineData("update-block")]
    [InlineData("delete-block")]
    [InlineData("validate")]
    [InlineData("invalid-range")]
    [InlineData("query-failure")]
    public async Task ChangesAndValidationUseOneTransaction(string operation)
    {
        SqlRecording sql = new();
        DbContextOptions<LocationPoolContext> options = new DbContextOptionsBuilder<LocationPoolContext>()
            .UseSqlServer(sql.Connection).Options;
        await using RecordingLocationContext context = new(options, sql);

        Task RecordOperation()
        {
            Assert.NotNull(context.Database.CurrentTransaction);
            sql.Record("Service");
            return operation switch
            {
                "invalid-range" => Task.FromException(new ReadingException("invalid range")),
                "query-failure" => Task.FromException(new InvalidOperationException("query failed")),
                _ => Task.CompletedTask
            };
        }

        IReadingBoundService bounds = (IReadingBoundService)BillingQueryStub.For(typeof(IReadingBoundService), _ => RecordOperation());
        IReadingBlockService blocks = (IReadingBlockService)BillingQueryStub.For(typeof(IReadingBlockService), _ => RecordOperation());
        IReadingCartableGetHandler cartable = (IReadingCartableGetHandler)BillingQueryStub.For(
            typeof(IReadingCartableGetHandler), _ => throw new InvalidOperationException("Unexpected reading cartable query."));
        ReadingBoundeController boundController = new(context, bounds, cartable);
        ReadingBlockController blockController = new(context, blocks);

        Task Execute() => operation switch
        {
            "update-bound" => boundController.Update(new ReadingBoundUpdateDto(), CancellationToken.None),
            "create-block" => blockController.Create(new ReadingBlockCreateDto(), CancellationToken.None),
            "update-block" => blockController.Update(new ReadingBlockUpdateDto(), CancellationToken.None),
            "delete-block" => blockController.Delete(new ReadingBlockDeleteDto(), CancellationToken.None),
            _ => boundController.IsValidUpdate(new ReadingBoundIsValidUpdateDto(), CancellationToken.None)
        };

        if (operation == "invalid-range")
            await Assert.ThrowsAsync<ReadingException>(Execute);
        else if (operation == "query-failure")
            await Assert.ThrowsAsync<InvalidOperationException>(Execute);
        else
            await Execute();

        Assert.Equal(IsolationLevel.Serializable, sql.Isolation);
        Assert.True(sql.TransactionDisposed);
        Assert.Equal(operation != "query-failure", sql.Committed);
        Assert.Equal(operation == "query-failure" ? ["Begin", "Service"] : new[] { "Begin", "Service", "Save", "Commit" },
            sql.Events.Where(item => item is "Begin" or "Service" or "Save" or "Commit"));
    }

    private sealed class RecordingLocationContext(DbContextOptions<LocationPoolContext> options, SqlRecording sql)
        : LocationPoolContext(options)
    {
        public override Task<int> SaveChangesAsync(CancellationToken cancellationToken = default)
        {
            Assert.NotNull(Database.CurrentTransaction);
            sql.Record("Save");
            return Task.FromResult(1);
        }
    }
}
