using System.Reflection;
using Aban360.ClaimPool.Application.Features.Request.Handler.Commands.Create.Contracts;
using Aban360.ClaimPool.Application.Features.Request.Handler.Queries.Contracts;
using Aban360.ClaimPool.Application.Features.Request.Validations;
using Aban360.ClaimPool.Domain.Constants;
using Aban360.ClaimPool.Domain.Features.Request.Dto.Commands;
using Aban360.ClaimPool.Domain.Features.Request.Dto.Queries;
using Aban360.ClaimPool.Persistence.Features.Request.Queries.Contracts;
using Aban360.Common.BaseEntities;
using Aban360.Common.Exceptions;
using Aban360.Common.Extensions;
using Aban360.Common.Literals;
using Aban360.OldCalcPool.Persistence.Features.Processing.Queries.Contracts;
using FluentValidation;
using Microsoft.Extensions.Configuration;
using Xunit;

public sealed class InstallmentRequestReadabilityTests
{
    private static readonly Type SetHandler = typeof(ISetInstallmentRequestHandler).Assembly.GetType(
        "Aban360.ClaimPool.Application.Features.Request.Handler.Commands.Create.Implementations.SetInstallmentRequestHandler", true)!;
    private static readonly Type DisplayHandler = typeof(IInstallmentDisplayHandler).Assembly.GetType(
        "Aban360.ClaimPool.Application.Features.Request.Handler.Queries.Implementations.InstallmentDisplayHandler", true)!;
    private const string BillId = "5562853516313";

    [Fact]
    public async Task PublicHandlerReadsFinalKartRowsBeforeAllocatingInstallmentSerials()
    {
        TrackingOutputDto tracking = new() { TrackNumber = 123, StringTrackNumber = "00000000123", ZoneId = 131420, BillId = BillId, StatusId = (int)TrackingStatusEnum.CalculationConfirmed };
        MoshtrakOutputDto customer = new() { ZoneId = tracking.ZoneId, StringTrackNumber = tracking.StringTrackNumber };
        List<string> calls = new();
        ConstructorInfo constructor = SetHandler.GetConstructors().Single();
        object[] dependencies = constructor.GetParameters().Select(parameter =>
        {
            if (parameter.ParameterType == typeof(IConfiguration)) return (object)new ConfigurationBuilder().Build();
            if (parameter.ParameterType == typeof(IValidator<InstallmentRequestInputDto>)) return (object)new InstallmentRequestValidator();
            AfterSaleQueryProxy proxy = (AfterSaleQueryProxy)DispatchProxy.Create(parameter.ParameterType, typeof(AfterSaleQueryProxy));
            proxy.Call = (method, args) =>
            {
                if (parameter.ParameterType == typeof(ITrackingQueryService))
                {
                    calls.Add("tracking");
                    return Task.FromResult(tracking);
                }
                if (parameter.ParameterType == typeof(IMoshtrakQueryService))
                {
                    calls.Add("moshtrak");
                    return Task.FromResult<IEnumerable<MoshtrakOutputDto>>([customer]);
                }
                if (parameter.ParameterType == typeof(IKartQueryService))
                {
                    calls.Add(method.Name);
                    Assert.Equal("GetAll", method.Name);
                    Assert.Equal(tracking.StringTrackNumber, args[0]);
                    Assert.Equal(tracking.ZoneId, args[1]);
                    return Task.FromResult<IEnumerable<KartGetDto>>([new() { Amount = 120000, Sum = 103900 }]);
                }
                if (parameter.ParameterType == typeof(IVariabService))
                {
                    calls.Add("variab");
                    Assert.Equal(4, args[1]);
                    // Stop at the allocation boundary without opening a database connection.
                    return Task.FromException<decimal[]>(new InvalidOperationException("allocation boundary"));
                }
                throw new InvalidOperationException($"Unexpected query {method.Name}");
            };
            return proxy;
        }).ToArray();
        ISetInstallmentRequestHandler handler = (ISetInstallmentRequestHandler)constructor.Invoke(dependencies);
        InstallmentRequestInputDto input = new() { TrackNumber = tracking.TrackNumber, InstallmentCount = 3, PrepaymentPercent = 20, MonthlyDuration = 1 };
        InvalidOperationException error = await Assert.ThrowsAsync<InvalidOperationException>(() => handler.Handle(input, CancellationToken.None));
        Assert.Equal("allocation boundary", error.Message);
        Assert.Equal(new[] { "tracking", "moshtrak", "GetAll", "variab" }, calls);
    }

    [Theory]
    [InlineData(0, 100)]
    [InlineData(3, 100)]
    [InlineData(1, 25)]
    [InlineData(3, 20)]
    [InlineData(9, 30)]
    public void ScheduleUsesAdjustedKartPayableAndMatchingPaymentIds(int count, int percent)
    {
        // The rejected portion of this refund makes pard - takhfif differ from jam_ha.
        KartGetDto[] rows = [new() { Amount = 120000, DiscountAmount = 10000, Sum = 110000 }, new() { Amount = -20000, Sum = -6100 }];
        InstallmentRequestInputDto input = new() { InstallmentCount = count, PrepaymentPercent = percent, MonthlyDuration = 1 };
        List<InstallmentRequestDataOutputDto> payments = Invoke<List<InstallmentRequestDataOutputDto>>(SetHandler, "CreateSchedule", input, rows, BillId, "1405/10/15");
        const long payable = 103900;
        long roundedPrepayment = (long)(payable * (percent / 100.0)) / 1000 * 1000;
        long each = percent == 100 ? 0 : (payable - roundedPrepayment) / count / 1000 * 1000;
        long prepayment = payable - each * count;
        Assert.Equal(payable, payments.Sum(row => row.Amount));
        Assert.Equal(percent == 100 ? 1 : count + 1, payments.Count);
        Assert.Equal(prepayment, payments[0].Amount);
        Assert.All(payments.Skip(1), row => Assert.Equal(each, row.Amount));
        for (int i = 0; i < payments.Count; i++)
        {
            Assert.Equal(i, payments[i].Queue);
            Assert.Equal(TransactionIdGenerator.GeneratePaymentId(payments[i].Amount, BillId, $"{CommonLiterals.BranchPayIdUniqueCode}0{i}"), payments[i].PaymentId);
        }
        if (count == 3 && percent == 20)
        {
            Assert.Equal(22900L, payments[0].Amount);
            Assert.NotEqual(TransactionIdGenerator.GeneratePaymentId(roundedPrepayment, BillId, $"{CommonLiterals.BranchPayIdUniqueCode}00"), payments[0].PaymentId);
        }
    }

    [Fact]
    public async Task ScheduleFlowsIntoGhestAndKartWithoutChangingAmountsOrIds()
    {
        InstallmentRequestInputDto input = new() { InstallmentCount = 3, PrepaymentPercent = 20, MonthlyDuration = 1 };
        KartGetDto[] rows = [new() { Amount = 120000, DiscountAmount = 10000, Sum = 110000 }, new() { Amount = -20000, Sum = -6100 }];
        TrackingOutputDto tracking = new() { TrackNumber = 123, StringTrackNumber = "00000000123", ZoneId = 131420, BillId = BillId };
        MoshtrakOutputDto customer = new() { ZoneId = tracking.ZoneId, StringTrackNumber = tracking.StringTrackNumber, CustomerNumber = 555 };
        ReportOutput<InstallmentRequestHeaderOutputDto, InstallmentRequestDataOutputDto> report =
            Invoke<ReportOutput<InstallmentRequestHeaderOutputDto, InstallmentRequestDataOutputDto>>(SetHandler, "CreateReport", input, rows, tracking, customer);
        List<InstallmentRequestDataOutputDto> payments = report.ReportData.ToList();
        Assert.Equal(103900L, report.ReportHeader.Amount);
        Assert.Equal(22900L, report.ReportHeader.PrePaymentAmount);
        Assert.Equal(27000L, report.ReportHeader.InstallmentAmount);

        ConstructorInfo constructor = SetHandler.GetConstructors().Single();
        object[] dependencies = constructor.GetParameters().Select(parameter =>
        {
            if (parameter.ParameterType == typeof(IConfiguration)) return (object)new ConfigurationBuilder().Build();
            if (parameter.ParameterType == typeof(IValidator<InstallmentRequestInputDto>)) return (object)new InstallmentRequestValidator();
            AfterSaleQueryProxy proxy = (AfterSaleQueryProxy)DispatchProxy.Create(parameter.ParameterType, typeof(AfterSaleQueryProxy));
            proxy.Call = (_, args) =>
            {
                Assert.Equal(typeof(IVariabService), parameter.ParameterType);
                Assert.Equal(tracking.ZoneId, args[0]);
                Assert.Equal(payments.Count, args[1]);
                return Task.FromResult(new decimal[] { 101, 102, 103, 104 });
            };
            return proxy;
        }).ToArray();
        object handler = constructor.Invoke(dependencies);
        Task<List<GhestInsertDto>> task = (Task<List<GhestInsertDto>>)SetHandler.GetMethod("CreateGhestRowsAsync", BindingFlags.NonPublic | BindingFlags.Instance)!.Invoke(handler, [payments, tracking, customer])!;
        List<GhestInsertDto> ghests = await task;
        Assert.Equal(4, ghests.Count);
        for (int i = 0; i < ghests.Count; i++)
        {
            Assert.Equal(payments[i].Amount, ghests[i].Payable);
            Assert.Equal(payments[i].Amount, ghests[i].Cod3);
            Assert.Equal(payments[i].PaymentId, ghests[i].PaymentId);
            Assert.Equal(payments[i].DueDateJalali, ghests[i].DueDateJalali);
            Assert.Equal(i, ghests[i].InstallmentNumber);
            Assert.Equal(i == 0 ? 0 : 1, ghests[i].Type);
            Assert.Equal(101m + i, ghests[i].Barge);
            Assert.Equal(tracking.StringTrackNumber, ghests[i].StringTrackNumber);
            Assert.Equal(customer.CustomerNumber, ghests[i].CustomerNumber);
        }
        KartInstallmentUpdateDto update = Invoke<KartInstallmentUpdateDto>(SetHandler, "CreateKartUpdate", input, customer, ghests);
        Assert.Equal(report.ReportHeader.PrePaymentAmount, update.FirstInstallment);
        Assert.Equal(report.ReportHeader.InstallmentAmount, update.Installment);
        Assert.Equal(input.InstallmentCount, update.InstallmentCount);
        Assert.Equal((long)input.PrepaymentPercent, update.InstallmentPercent);
        Assert.Equal(tracking.StringTrackNumber, update.StringTrackNumber);
    }

    [Theory]
    [InlineData("1405/11/01", "1405/11/05")]
    [InlineData("1405/11/05", "1405/11/05")]
    [InlineData("1405/11/06", "1405/11/15")]
    [InlineData("1405/11/15", "1405/11/15")]
    [InlineData("1405/11/16", "1405/11/25")]
    [InlineData("1405/11/25", "1405/11/25")]
    public void DueDateBucketsAndYearRolloverArePreserved(string date, string firstDueDate)
    {
        string[] dates = Invoke<string[]>(SetHandler, "CalculateDueDates", date, 3, 2);
        Assert.Equal(new[] { firstDueDate, $"1406/01/{firstDueDate[^2..]}", $"1406/03/{firstDueDate[^2..]}" }, dates);
    }

    [Theory]
    [InlineData("1405/09/26", 1, "1405/10/05", "1405/11/05", "1405/12/05")]
    [InlineData("1405/11/26", 2, "1405/12/05", "1406/02/05", "1406/04/05")]
    [InlineData("1405/12/26", 1, "1406/01/05", "1406/02/05", "1406/03/05")]
    [InlineData("1405/12/29", 3, "1406/01/05", "1406/04/05", "1406/07/05")]
    public void DueDatesAfterDay25StartInTheNextMonth(string date, int monthlyDuration, string firstDueDate, string secondDueDate, string thirdDueDate)
    {
        string[] dates = Invoke<string[]>(SetHandler, "CalculateDueDates", date, 3, monthlyDuration);
        Assert.Equal(new[] { firstDueDate, secondDueDate, thirdDueDate }, dates);
    }

    [Fact]
    public void ExistingValidationAndValidationOrderArePreserved()
    {
        foreach (TrackingStatusEnum status in Enum.GetValues<TrackingStatusEnum>())
        foreach (int duration in new[] { 0, 1, 3, 4 })
        foreach (int count in new[] { 0, 1, 9, 10 })
        foreach (int percent in new[] { 20, 100 })
        {
            InstallmentRequestInputDto input = new() { MonthlyDuration = duration, InstallmentCount = count, PrepaymentPercent = percent };
            string? expected = status is not (TrackingStatusEnum.CalculationConfirmed or TrackingStatusEnum.AmountIsConfirmed) ? ExceptionLiterals.InvalidStatusId :
                duration > 3 ? ExceptionLiterals.InvalidMonthlyDuration(3) : count > 9 ? ExceptionLiterals.InvalidFewInstallmentCount(9) :
                count == 0 && percent != 100 ? ExceptionLiterals.InvalidInstallmentCount : null;
            MethodInfo validate = SetHandler.GetMethod("ValidateRequest", BindingFlags.NonPublic | BindingFlags.Static)!;
            if (expected is null)
            {
                validate.Invoke(null, [(int)status, input]);
                continue;
            }
            TargetInvocationException error = Assert.Throws<TargetInvocationException>(() => validate.Invoke(null, [(int)status, input]));
            Assert.Equal(expected, Assert.IsType<InvalidTrackingException>(error.InnerException).Message);
        }
    }

    [Fact]
    public void DisplayUsesStoredInstallmentMetadataAndGhestTotals()
    {
        TrackingOutputDto tracking = new() { TrackNumber = 123, BillId = "5562853516313", RegionTitle = "region", ZoneTitle = "zone", ServiceGroupTitle = "sale" };
        MoshtrakOutputDto customer = new() { FirstName = "first", Surname = "last" };
        KartGetDto firstKart = new() { FirstInstallment = 3000, InstallmentCount = 2, InstallmentPercent = 30, Installment = 3500 };
        InstallmentRequestDataOutputDto[] payments = [new(3000, "1405/10/15", "p0", 0), new(3500, "1405/11/15", "p1", 1), new(3500, "1405/12/15", "p2", 2)];
        ReportOutput<InstallmentRequestHeaderOutputDto, InstallmentRequestDataOutputDto> result =
            Invoke<ReportOutput<InstallmentRequestHeaderOutputDto, InstallmentRequestDataOutputDto>>(DisplayHandler, "CreateReport", 123, tracking, customer, firstKart, payments);
        Assert.Equal(10000L, result.ReportHeader.Amount);
        Assert.Equal(3000L, result.ReportHeader.PrePaymentAmount);
        Assert.Equal(3500L, result.ReportHeader.InstallmentAmount);
        Assert.Equal(2, result.ReportHeader.InstallmentCount);
        Assert.Equal(30, result.ReportHeader.PrePaymentPercent);
        Assert.Equal(3, result.ReportHeader.RecordCount);
        Assert.Equal(123, result.ReportHeader.TrackNumber);
        Assert.Equal("first last", result.ReportHeader.FullName);
        Assert.Equal(payments, result.ReportData);
    }

    private static T Invoke<T>(Type type, string method, params object?[] args) =>
        (T)type.GetMethod(method, BindingFlags.NonPublic | BindingFlags.Static)!.Invoke(null, args)!;
}
