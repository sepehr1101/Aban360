using System.Net;
using System.Reflection;
using System.Security.Claims;
using Aban360.CalculationPool.Domain.Constants;
using Aban360.CalculationPool.Domain.Features.Rule.Dto.Queries;
using Aban360.CalculationPool.Domain.Features.Sale.Dto.Input;
using Aban360.CalculationPool.Domain.Features.Sale.Dto.Output;
using Aban360.Common.ApplicationUser;
using Aban360.OldCalcPool.Domain.Features.Rules.Dto.Queries;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Configuration;
using Xunit;

public sealed class TankerConfirmationTests
{
    [Theory]
    [InlineData(TankerWaterSaleStateEnum.WithTanker, 375)]
    [InlineData(TankerWaterSaleStateEnum.WithoutTanker, 0)]
    public async Task ConfirmCarriesDeliveryThroughRegionalBillToWarehouse(
        TankerWaterSaleStateEnum saleState, int delivery)
    {
        AuxiliarySqlState state = new();
        TankerCalculationResultOutputDto result = await Confirm(state, new NumberSequence(), saleState);

        Assert.True(state.Report.Committed);
        Assert.Equal(4, state.Report.Commands.Count);
        Assert.All(state.Report.Commands, command => Assert.True(command.SameTransaction));
        Assert.Contains("[131302]", state.Report.Commands[0].Sql);
        var regional = state.Report.Commands[1];
        Assert.Contains("[131302].dbo.bed_bes", regional.Sql, StringComparison.OrdinalIgnoreCase);
        Assert.Matches(@"(?i)\bzabresani\s*,", regional.Sql);
        Assert.Matches(@"(?i)@zabresani\s*,", regional.Sql);
        Assert.Equal(delivery, Amount(regional.Parameters, "Zabresani"));
        Assert.Equal(delivery, result.Delivery);

        var warehouse = state.Report.Commands[2];
        Assert.Contains("[CustomerWarehouse].dbo.Bills", warehouse.Sql, StringComparison.OrdinalIgnoreCase);
        Assert.Matches(@"(?i)\bb\.zabresani\s+Item9\b", warehouse.Sql);
        Assert.Matches(@"(?i)\bb\.baha\s+SumItems\b", warehouse.Sql);
        Assert.Equal(17, Amount(warehouse.Parameters, "BedBesId"));
        decimal items = new[] { "AbBaha", "Shahrdari", "Bodjeh", "ZaribFasl", "Zabresani" }
            .Sum(name => Amount(regional.Parameters, name));
        Assert.Equal(result.Final, items);
        Assert.Equal(decimal.Truncate(items), Amount(regional.Parameters, "Baha"));
        Assert.Contains("CustomerWarehouse.dbo.OpLog", state.Report.Commands[3].Sql);
        Assert.True(state.Report.Events.IndexOf("Commit") > state.Report.Events.IndexOf("Execute4"));
    }

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(4)]
    public async Task FailedWriteStopsConfirmationBeforeCommitAndRetryRunsANewTransaction(int failedWrite)
    {
        AuxiliarySqlState failed = new();
        failed.Report.Mode = "failure";
        failed.Report.At = failedWrite;
        NumberSequence numbers = new();

        InvalidOperationException error = await Assert.ThrowsAsync<InvalidOperationException>(() => Confirm(failed, numbers));
        Assert.Equal("sql-step-failed", error.Message);
        Assert.Equal(failedWrite, failed.Report.Commands.Count);
        Assert.All(failed.Report.Commands, command => Assert.True(command.SameTransaction));
        Assert.False(failed.Report.Committed);
        Assert.True(failed.Report.TransactionDisposed);
        Assert.True(failed.Report.ConnectionDisposed);

        AuxiliarySqlState retry = new();
        TankerCalculationResultOutputDto result = await Confirm(retry, numbers);
        Assert.True(retry.Report.Committed);
        Assert.Equal(4, retry.Report.Commands.Count);
        Assert.Equal(2, numbers.Barge);
        Assert.Equal(2, numbers.CustomerSerial);
        Assert.EndsWith("002", result.CustomerNumber.ToString());
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task RepeatedConfirmCurrentlyCreatesSeparateSales(bool overlap)
    {
        NumberSequence numbers = new();
        AuxiliarySqlState first = new();
        AuxiliarySqlState second = new();
        if (overlap)
        {
            first.Report.Mode = "gate";
            first.Report.At = 1;
        }
        Task<TankerCalculationResultOutputDto> firstSale = Confirm(first, numbers);
        TankerCalculationResultOutputDto secondResult;
        if (overlap)
        {
            try
            {
                Assert.False(firstSale.IsCompleted);
                Assert.Single(first.Report.Commands);
                secondResult = await Confirm(second, numbers);
                Assert.False(first.Report.Committed);
            }
            finally
            {
                first.Report.Gate.TrySetResult();
            }
        }
        else
        {
            await firstSale;
            secondResult = await Confirm(second, numbers);
        }

        TankerCalculationResultOutputDto firstResult = await firstSale;
        Assert.True(first.Report.Committed);
        Assert.True(second.Report.Committed);
        Assert.NotEqual(firstResult.CustomerNumber, secondResult.CustomerNumber);
        Assert.NotEqual(firstResult.BillId, secondResult.BillId);
    }

    private static decimal Amount(Dictionary<string, object> parameters, string name) =>
        Convert.ToDecimal(parameters.Single(entry => entry.Key.Equals(name, StringComparison.OrdinalIgnoreCase)).Value);

    private static async Task<TankerCalculationResultOutputDto> Confirm(AuxiliarySqlState state, NumberSequence numbers,
        TankerWaterSaleStateEnum saleState = TankerWaterSaleStateEnum.WithTanker)
    {
        HttpContextAccessor context = new() { HttpContext = new DefaultHttpContext() };
        context.HttpContext.Connection.RemoteIpAddress = IPAddress.Loopback;
        Type handlerType = typeof(TankerConfirmationFixture.TankerInsertHandler);
        ConstructorInfo constructor = handlerType.GetConstructors().Single();
        object Dependency(ParameterInfo parameter)
        {
            if (parameter.ParameterType == typeof(IHttpContextAccessor)) return context;
            if (parameter.ParameterType == typeof(IConfiguration)) return new ConfigurationBuilder().Build();
            TankerQueryProxy proxy = (TankerQueryProxy)DispatchProxy.Create(parameter.ParameterType, typeof(TankerQueryProxy));
            proxy.Respond = method => method.Name switch
            {
                "GetAndRenew" => Task.FromResult((decimal)Interlocked.Increment(ref numbers.Barge)),
                "RenewBrageMotamAndGet" => Task.FromResult((decimal)Interlocked.Increment(ref numbers.CustomerSerial)),
                _ when method.ReturnType == typeof(Task<ZaribCQueryDto>) => Task.FromResult(new ZaribCQueryDto { C = 1 }),
                _ when method.ReturnType == typeof(Task<ZaribGetDto>) => Task.FromResult(new ZaribGetDto { Zb = 1 }),
                _ when method.ReturnType == typeof(Task<TankerTariffGetDto>) =>
                    Task.FromResult(new TankerTariffGetDto { WaterFormula = "M*125", CommonSS = 1 }),
                _ when method.ReturnType == typeof(Task<TankerWaterDistanceTariffOutputDto>) =>
                    Task.FromResult(new TankerWaterDistanceTariffOutputDto { Amount = 125 }),
                _ when method.ReturnType == typeof(Task<string>) => Task.FromResult(parameter.ParameterType.Name == "IT52QueryService" ? "123" : "Test zone"),
                _ => throw new InvalidOperationException($"Unexpected dependency: {parameter.ParameterType.Name}.{method.Name}")
            };
            return proxy;
        }

        WorkflowRecordingConnectionBase.Current.Value = state;
        try
        {
            TankerConfirmationFixture.TankerInsertHandler handler = (TankerConfirmationFixture.TankerInsertHandler)
                constructor.Invoke(constructor.GetParameters().Select(Dependency).ToArray());
            AppUser user = new(new ClaimsPrincipal(new ClaimsIdentity(
                [new Claim(ClaimTypes.Name, "test-user"), new Claim(ClaimTypes.GivenName, "Test User"),
                    new Claim(ClaimTypes.UserData, "22222222-2222-2222-2222-222222222222")], "tests")));
            return await handler.Handle(new TankerInsertInputDto
            {
                FirstName = "Test", Surname = "Customer", Address = "Test address", MobileNumber = "09120000000",
                ZoneId = 131302, Distance = 12, Consumption = 3, SaleState = saleState, IsConfirm = true
            }, user, CancellationToken.None);
        }
        finally
        {
            WorkflowRecordingConnectionBase.Current.Value = null;
        }
    }

    private sealed class NumberSequence
    {
        public int Barge;
        public int CustomerSerial;
    }

    public class TankerQueryProxy : DispatchProxy
    {
        public Func<MethodInfo, object> Respond { get; set; } = null!;
        protected override object Invoke(MethodInfo? targetMethod, object?[]? args) => Respond(targetMethod!);
    }
}
