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
    private const int Barge = 81735;
    private const string LockDate = "1405/08/01";

    [Fact]
    public async Task HistoryAndDeletionUseTheSameTransactionAndSelectedRow()
    {
        AuxiliarySqlState state = new();
        await Delete(state);

        Assert.Equal(4, state.Report.Commands.Count);
        Assert.All(state.Report.Commands, command => Assert.True(command.SameTransaction));
        (string sql, Dictionary<string, object> parameters, _) = state.Report.Commands[2];
        Assert.Contains("INSERT INTO [131302].dbo.Hbedbes", sql, StringComparison.OrdinalIgnoreCase);
        Assert.Matches(@"(?i)FROM \[131302\]\.dbo\.bed_bes\s+WHERE id = @id AND town = @ZoneId", sql);
        Assert.Matches(@"(?i)DELETE FROM \[131302\]\.dbo\.bed_bes\s+WHERE id = @id AND town = @ZoneId", sql);
        Assert.Equal(ZoneId, parameters["ZoneId"]);
        Assert.Equal(CustomerNumber, parameters["CustomerNumber"]);
        Assert.Equal(LockDate, parameters["dateCheckJalali"]);
        Assert.All(state.Report.Commands.Take(3), command =>
        {
            Assert.Equal(ZoneId, command.Parameters["ZoneId"]);
            Assert.Equal(CustomerNumber, command.Parameters["CustomerNumber"]);
            Assert.Equal(Barge, command.Parameters["Barge"]);
            Assert.Contains("@Barge", command.Sql, StringComparison.OrdinalIgnoreCase);
        });
        string warehouseSql = state.Report.Commands[1].Sql;
        const string collation = "COLLATE SQL_Latin1_General_CP1_CI_AS";
        Assert.Contains($"b.date_bed {collation} = w.RegisterDay {collation}", warehouseSql, StringComparison.OrdinalIgnoreCase);
        Assert.Contains($"b.sh_ghabs1 {collation} = w.BillId {collation}", warehouseSql, StringComparison.OrdinalIgnoreCase);
        Assert.Contains($"b.sh_pard1 {collation} = w.PayId {collation}", warehouseSql, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("OpLog", state.Report.Commands[3].Sql, StringComparison.OrdinalIgnoreCase);
        Assert.True(state.Report.Committed);
        Assert.True(state.Report.Events.IndexOf("Commit") > state.Report.Events.IndexOf("Execute4"));
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(0)]
    public async Task MissingHistoryOrEligibleRowRollsBackWarehouseDeletion(int archiveResult)
    {
        AuxiliarySqlState state = new();
        state.Report.AffectedRows = sql => sql.Contains(".dbo.Hbedbes", StringComparison.OrdinalIgnoreCase) ? archiveResult : 1;

        Exception? error = await Record.ExceptionAsync(() => Delete(state));

        if (archiveResult == -1)
            Assert.IsType<InvalidBillCommandException>(error);
        else
            Assert.IsType<ReadingException>(error);
        Assert.Equal(3, state.Report.Commands.Count);
        Assert.False(state.Report.Committed);
        Assert.True(state.Report.TransactionDisposed);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(2)]
    public async Task MissingOrAmbiguousWarehouseBillRollsBackTheSaleUpdate(int warehouseRows)
    {
        AuxiliarySqlState state = new();
        state.Report.AffectedRows = sql => sql.Contains("CustomerWarehouse", StringComparison.OrdinalIgnoreCase) ? warehouseRows : 1;

        await Assert.ThrowsAsync<InvalidBillCommandException>(() => Delete(state));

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

    internal static async Task Delete(AuxiliarySqlState state)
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
            await handler.Handle(new TankerDeleteInputDto { ZoneId = ZoneId, CustomerNumber = CustomerNumber, Barge = Barge },
                new AppUserManual(), CancellationToken.None);
        }
        finally
        {
            WorkflowRecordingConnectionBase.Current.Value = null;
        }
    }
}
