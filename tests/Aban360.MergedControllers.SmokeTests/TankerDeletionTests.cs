using System.Net;
using System.Reflection;
using Aban360.CalculationPool.Domain.Features.Sale.Dto.Input;
using Aban360.CalculationPool.Domain.Features.Sale.Dto.Output;
using Aban360.Common.ApplicationUser;
using Aban360.Common.Exceptions;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Configuration;
using Xunit;

public sealed class TankerDeletionTests
{
    private const int ZoneId = 131302;
    private const int CustomerNumber = 42005;
    private const string LockDate = "1405/08/01";

    [Fact]
    public async Task HistoryAndDeletionUseTheSameTransactionAndSelectedRow()
    {
        AuxiliarySqlState state = new();
        await Delete(state);

        Assert.Equal(4, state.Report.Commands.Count);
        Assert.All(state.Report.Commands, command => Assert.True(command.SameTransaction));
        (string sql, Dictionary<string, object> parameters, _) = state.Report.Commands[1];
        Assert.Contains("INSERT INTO [131302].dbo.Hbedbes", sql, StringComparison.OrdinalIgnoreCase);
        Assert.Matches(@"(?i)FROM \[131302\]\.dbo\.bed_bes\s+WHERE id = @id AND town = @ZoneId", sql);
        Assert.Matches(@"(?i)DELETE FROM \[131302\]\.dbo\.bed_bes\s+WHERE id = @id AND town = @ZoneId", sql);
        Assert.Equal(ZoneId, parameters["ZoneId"]);
        Assert.Equal(CustomerNumber, parameters["CustomerNumber"]);
        Assert.Equal(LockDate, parameters["dateCheckJalali"]);
        Assert.Contains("CustomerWarehouse", state.Report.Commands[2].Sql, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("OpLog", state.Report.Commands[3].Sql, StringComparison.OrdinalIgnoreCase);
        Assert.True(state.Report.Committed);
        Assert.True(state.Report.Events.IndexOf("Commit") > state.Report.Events.IndexOf("Execute4"));
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(0)]
    public async Task MissingHistoryOrEligibleRowStopsBeforeWarehouseDeletion(int archiveResult)
    {
        AuxiliarySqlState state = new();
        state.Report.AffectedRows = sql => sql.Contains(".dbo.Hbedbes", StringComparison.OrdinalIgnoreCase) ? archiveResult : 1;

        Exception? error = await Record.ExceptionAsync(() => Delete(state));

        if (archiveResult == -1)
            Assert.IsType<InvalidBillCommandException>(error);
        else
            Assert.IsType<ReadingException>(error);
        Assert.Equal(2, state.Report.Commands.Count);
        Assert.False(state.Report.Committed);
        Assert.True(state.Report.TransactionDisposed);
    }

    [Theory]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(4)]
    public async Task FailedWriteDisposesTransactionWithoutCommitting(int step)
    {
        AuxiliarySqlState state = new();
        state.Report.Mode = "failure";
        state.Report.At = step;

        InvalidOperationException error = await Assert.ThrowsAsync<InvalidOperationException>(() => Delete(state));

        Assert.Equal("sql-step-failed", error.Message);
        Assert.Equal(step, state.Report.Commands.Count);
        Assert.False(state.Report.Committed);
        Assert.True(state.Report.TransactionDisposed);
    }

    private static async Task Delete(AuxiliarySqlState state)
    {
        HttpContextAccessor context = new() { HttpContext = new DefaultHttpContext() };
        context.HttpContext.Connection.RemoteIpAddress = IPAddress.Loopback;
        object Resolve(ParameterInfo parameter)
        {
            Type contract = parameter.ParameterType;
            if (contract == typeof(IHttpContextAccessor)) return context;
            if (contract == typeof(IConfiguration)) return new ConfigurationBuilder().Build();
            return BillingQueryStub.For(contract, method => method.Name switch
            {
                "IsUserInZone" => Task.FromResult<IEnumerable<int>>([ZoneId]),
                "GetDateCheck" => Task.FromResult(LockDate),
                "Get" => Task.FromResult(new TankerOutputDto
                {
                    ZoneId = ZoneId, CustomerNumber = CustomerNumber,
                    RegisterDateJalali = "1405/08/03", Amount = 123450,
                }),
                _ => throw new InvalidOperationException($"Unexpected test dependency: {contract.Name}.{method.Name}")
            });
        }

        WorkflowRecordingConnectionBase.Current.Value = state;
        try
        {
            ConstructorInfo constructor = typeof(ReturnTransactionFixture.TankerDeleteHandler).GetConstructors().Single();
            ReturnTransactionFixture.TankerDeleteHandler handler = (ReturnTransactionFixture.TankerDeleteHandler)
                constructor.Invoke(constructor.GetParameters().Select(Resolve).ToArray());
            await handler.Handle(new TankerDeleteInputDto { ZoneId = ZoneId, CustomerNumber = CustomerNumber },
                new AppUserManual(), CancellationToken.None);
        }
        finally
        {
            WorkflowRecordingConnectionBase.Current.Value = null;
        }
    }
}
