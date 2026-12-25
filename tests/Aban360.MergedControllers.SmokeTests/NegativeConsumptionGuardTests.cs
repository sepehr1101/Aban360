using System.Reflection;
using System.Runtime.CompilerServices;
using Aban360.CalculationPool.Application.Features.MeterReading.Services;
using Aban360.CalculationPool.Domain.Constants;
using Aban360.CalculationPool.Domain.Features.MeterReading.Dtos.Commands;
using Aban360.CalculationPool.Domain.Features.MeterReading.Dtos.Queries;
using Aban360.Common.ApplicationUser;
using Aban360.Common.Exceptions;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Configuration;
using Xunit;

public sealed class NegativeConsumptionGuardTests
{
    [Theory]
    [InlineData(6, 80, 6, 100, true)]
    [InlineData(6, 120, 6, 100, true)]
    [InlineData(6, 100, 6, 80, false)]
    [InlineData(0, 80, 0, 100, true)]
    [InlineData(0, 100, 0, 100, false)]
    [InlineData(0, 120, 0, 100, false)]
    [InlineData(3, 80, 3, 100, false)]
    [InlineData(5, 6, 5, 100, false)]
    [InlineData(null, 80, 6, 100, true)]
    [InlineData(6, null, 0, 80, true)]
    [InlineData(null, null, 6, 100, false)]
    [InlineData(null, null, 0, 80, true)]
    [InlineData(3, -1, 3, 100, true)]
    [InlineData(5, -1, 5, 100, true)]
    [InlineData(4, -1, 4, 100, true)]
    [InlineData(null, null, 3, -1, true)]
    [InlineData(3, 0, 3, -1, false)]
    public void EditValidatesEffectiveMeterStateAndNumbers(int? inputState, int? inputNumber,
        int oldState, int oldCurrent, bool rejected)
    {
        Type type = typeof(IMeterReadingDetailService).Assembly.GetTypes().Single(t =>
            t.Name == "MeterReadingDetailService");
        object service = RuntimeHelpers.GetUninitializedObject(type);
        MethodInfo method = type.GetMethod("MeterReadingDetailUpdateCounterStateValidate",
            BindingFlags.Instance | BindingFlags.NonPublic)!;
        MeterReadingDetailUpdateDto input = new() { Id = 1, CurrentNumber = inputNumber, CurrentCounterStateCode = (short?)inputState };
        MeterReadingDetailDataOutputDto stored = new() { PreviousNumber = 100, CurrentNumber = oldCurrent, CurrentCounterStateCode = (short)oldState };
        if (rejected)
        {
            TargetInvocationException error = Assert.Throws<TargetInvocationException>(() => method.Invoke(service, [input, stored]));
            Assert.IsType<ReadingException>(error.InnerException);
        }
        else
        {
            method.Invoke(service, [input, stored]);
        }
    }

    [Theory]
    [InlineData(false, 6, 100, 80, -20, -20)]
    [InlineData(true, 6, 100, 80, -20, -20)]
    [InlineData(false, 6, 100, 120, 0, 0)]
    [InlineData(true, 6, 100, 120, 0, 0)]
    [InlineData(false, 0, 100, 80, 0, 0)]
    [InlineData(true, 0, 100, 80, 0, 0)]
    [InlineData(false, 3, 100, 80, -20, 20)]
    [InlineData(true, 3, 100, 80, 20, -20)]
    [InlineData(false, 3, 100, -1, 0, 0)]
    [InlineData(true, 3, 100, -1, 0, 0)]
    [InlineData(false, 5, -1, 0, 0, 0)]
    [InlineData(true, 5, -1, 0, 0, 0)]
    public async Task BothConfirmationStagesRejectBeforeAnyIssuanceOrWorkflowWrite(bool amountStage,
        int state, int previous, int current, double consumption, double average)
    {
        MeterReadingDetailDataOutputDto invalid = new()
        {
            Id = 1, BillId = "1234567890001", ZoneId = 131302, CurrentCounterStateCode = (short)state,
            PreviousNumber = previous, CurrentNumber = current, Consumption = consumption, MonthlyConsumption = average
        };
        bool failedOperation = false;
        int reads = 0;
        MeterFlowStepEnum step = amountStage ? MeterFlowStepEnum.ConsumptionChecked : MeterFlowStepEnum.Calculated;
        Type type = typeof(IMeterFlowService).Assembly.GetTypes().Single(t => t.Name == "MeterFlowService");
        ConstructorInfo constructor = type.GetConstructors().Single();
        IMeterFlowService service = (IMeterFlowService)constructor.Invoke(constructor.GetParameters().Select(Resolve).ToArray());
        AppUserManual user = new();

        ReadingException error = amountStage
            ? await Assert.ThrowsAsync<ReadingException>(() => service.CalculationConfirmationAsync(9, user.UserId, CancellationToken.None))
            : await Assert.ThrowsAsync<ReadingException>(() => service.ConsumptionCheckedAsync(9, user, CancellationToken.None));
        Assert.Contains("تعداد 2 رکورد", error.Message);
        Assert.EndsWith("شناسه قبض موارد نامعتبر: 1234567890001، 1234567890002", error.Message);
        Assert.Equal(1, reads);
        Assert.Equal(amountStage, failedOperation);

        object Resolve(ParameterInfo parameter)
        {
            Type contract = parameter.ParameterType;
            if (contract == typeof(IHttpContextAccessor)) return new HttpContextAccessor();
            if (contract == typeof(IConfiguration)) return new ConfigurationBuilder().Build();
            return BillingQueryStub.For(contract, (method, args) =>
            {
                if (method.Name == "EnsureEnabledAsync") return Task.CompletedTask;
                if (method.Name == "TryBegin") return Task.FromResult(new IdempotentOperationResultDto { Acquired = true });
                if (method.Name == "Fail") { failedOperation = true; return Task.CompletedTask; }
                if (method.Name == "GetMeterFlowValidation") return Task.FromResult(new MeterFlowValidationDto { MeterFlowStepId = step });
                if (method.Name == "GetFirstFlowId") return Task.FromResult(5);
                if (method.ReturnType == typeof(Task<MeterFlowGetDto>)) return Task.FromResult(new MeterFlowGetDto { FirstFlowId = 5, MeterFlowStepId = step });
                if (method.ReturnType == typeof(Task<IEnumerable<MeterReadingDetailDataOutputDto>>))
                {
                    Assert.Equal(5, args[0]);
                    Assert.Equal(false, args[1]);
                    reads++;
                    return Task.FromResult<IEnumerable<MeterReadingDetailDataOutputDto>>([
                        invalid, invalid with { Id = 2, BillId = "1234567890002" },
                        invalid with { Id = 3, BillId = "1234567890003", ExcludedByUserId = Guid.NewGuid() },
                        invalid with { Id = 4, BillId = "1234567890004", RemovedByUserId = Guid.NewGuid() }
                    ]);
                }
                if (method.Name == "IsUserInZone") return Task.FromResult<IEnumerable<int>>([131302]);
                throw new InvalidOperationException($"Unexpected dependency after validation: {contract.Name}.{method.Name}");
            });
        }
    }

    [Theory]
    [InlineData(1)]
    [InlineData(5)]
    [InlineData(6)]
    [InlineData(12)]
    public void ConfirmationErrorShowsTotalAndAtMostFirstFiveInvalidBillIds(int invalidCount)
    {
        Type type = typeof(IMeterFlowService).Assembly.GetTypes().Single(t => t.Name == "MeterFlowService");
        MethodInfo method = type.GetMethod("ValidateConsumptionForConfirmation", BindingFlags.Static | BindingFlags.NonPublic)!;
        MeterReadingDetailDataOutputDto invalid = new()
        {
            CurrentCounterStateCode = 6, PreviousNumber = 100, CurrentNumber = 80, Consumption = -20
        };
        List<MeterReadingDetailDataOutputDto> readings =
        [
            invalid with { BillId = "9999999990001", ExcludedByUserId = Guid.NewGuid() },
            invalid with { BillId = "9999999990002", RemovedByUserId = Guid.NewGuid() },
            new() { BillId = "9999999990003", CurrentCounterStateCode = 0, PreviousNumber = 100, CurrentNumber = 110, Consumption = 10 }
        ];
        string[] billIds = Enumerable.Range(1, invalidCount).Select(i => $"123456789{i:D4}").ToArray();
        readings.AddRange(billIds.Select(billId => invalid with { BillId = billId }));

        TargetInvocationException error = Assert.Throws<TargetInvocationException>(() => method.Invoke(null, [readings]));
        ReadingException actual = Assert.IsType<ReadingException>(error.InnerException);
        Assert.Contains($"تعداد {invalidCount} رکورد", actual.Message);
        string label = invalidCount > 5 ? "شناسه قبض ۵ مورد اول" : "شناسه قبض موارد نامعتبر";
        Assert.EndsWith($"{label}: {string.Join("، ", billIds.Take(5))}", actual.Message);
        foreach (string billId in billIds.Skip(5).Concat(["9999999990001", "9999999990002", "9999999990003"]))
        {
            Assert.DoesNotContain(billId, actual.Message);
        }
    }

    [Fact]
    public void MissingBillIdDoesNotHideTheInvalidReading()
    {
        Type type = typeof(IMeterFlowService).Assembly.GetTypes().Single(t => t.Name == "MeterFlowService");
        MethodInfo method = type.GetMethod("ValidateConsumptionForConfirmation", BindingFlags.Static | BindingFlags.NonPublic)!;
        MeterReadingDetailDataOutputDto[] readings =
        [
            new() { BillId = "", CurrentCounterStateCode = 6, PreviousNumber = 100, CurrentNumber = 80, Consumption = -20 }
        ];
        TargetInvocationException error = Assert.Throws<TargetInvocationException>(() => method.Invoke(null, [readings]));
        ReadingException actual = Assert.IsType<ReadingException>(error.InnerException);
        Assert.Contains("تعداد 1 رکورد", actual.Message);
        Assert.EndsWith("شناسه قبض موارد نامعتبر: فاقد شناسه قبض", actual.Message);
    }

    [Fact]
    public void ValidReadingsAndExcludedOrRemovedInvalidReadingsPassConfirmationGuard()
    {
        Type type = typeof(IMeterFlowService).Assembly.GetTypes().Single(t => t.Name == "MeterFlowService");
        MethodInfo method = type.GetMethod("ValidateConsumptionForConfirmation", BindingFlags.Static | BindingFlags.NonPublic)!;
        MeterReadingDetailDataOutputDto[] readings =
        [
            new() { CurrentCounterStateCode = 6, PreviousNumber = 100, CurrentNumber = 100, Consumption = 0 },
            new() { CurrentCounterStateCode = 0, PreviousNumber = 100, CurrentNumber = 120, Consumption = 20 },
            new() { CurrentCounterStateCode = 3, PreviousNumber = 100, CurrentNumber = 80, Consumption = 20 },
            new() { CurrentCounterStateCode = 5, PreviousNumber = 990, CurrentNumber = 6, Consumption = 15 },
            new() { CurrentCounterStateCode = 6, PreviousNumber = 100, CurrentNumber = 80, Consumption = -20, ExcludedByUserId = Guid.NewGuid() },
            new() { CurrentCounterStateCode = 0, PreviousNumber = 100, CurrentNumber = 80, Consumption = -20, RemovedByUserId = Guid.NewGuid() }
        ];
        method.Invoke(null, [readings]);
    }
}
