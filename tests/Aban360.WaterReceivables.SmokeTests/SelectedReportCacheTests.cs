using Aban360.Common.Caching;
using Aban360.Common.Exceptions;
using Aban360.ReportPool.Application.Extensions;
using Aban360.ReportPool.Application.Features.BuiltsIns.PaymentTransacionts.Handlers.Contracts;
using Aban360.ReportPool.Application.Features.BuiltsIns.WaterTransactions.Handlers.Contracts;
using Aban360.ReportPool.Domain.Features.BuiltIns.WaterTransactions.Inputs;
using Aban360.ReportPool.Persistence.Features.BuiltIns.PaymentTransactions.Contracts;
using Aban360.ReportPool.Persistence.Features.BuiltIns.WaterTransactions.Contracts;
using DNTPersianUtils.Core;
using FluentValidation;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using System.Collections;
using System.Reflection;
using Xunit;

public sealed class SelectedReportCacheTests
{
    [Theory]
    [InlineData(typeof(IFinancialStatementTotalHandler), typeof(IFinancialStatementQueryService), "Handle")]
    [InlineData(typeof(IWaterSaleSummaryByZoneHandler), typeof(IWaterSaleSummaryByZoneQueryService), "Handle")]
    [InlineData(typeof(IWaterIncomeAndConsumptionSummaryHandler), typeof(IWaterIncomeAndConsumptionSummaryQueryService), "Handle")]
    [InlineData(typeof(IWaterIncomeAndConsumptionSummaryByUsageGroupHandler), typeof(IWaterIncomeAndConsumptionSummaryByUsageGroupQueryService), "Handle")]
    [InlineData(typeof(IWaterIncomeDiscountSummaryHandler), typeof(IWaterIncomeDiscountSummaryQueryService), "Handle")]
    [InlineData(typeof(IWaterIncomeDiscountSummaryByUsageGroupHandler), typeof(IWaterIncomeDiscountSummaryByUsageGroupQueryService), "Handle")]
    [InlineData(typeof(IConsumptionAverageAnalysisHandler), typeof(IConsumptionAverageAnalysisQueryService), "Handle")]
    [InlineData(typeof(IConsumptionAverageManagementSummaryByUsageHandler), typeof(IConsumptionAverageManagementSummaryByUsageQueryService), "Handle")]
    [InlineData(typeof(IConsumptionAverageManagementSummaryByUsageHandler), typeof(IConsumptionAverageManagementSummaryByUsageQueryService), "HandleSummary")]
    [InlineData(typeof(IReadingStatusStatementSummaryByUsageHandler), typeof(IReadingStatusStatementSummaryByUsageQueryService), "Handle")]
    [InlineData(typeof(IReadingListDetailHandler), typeof(IReadingListDetailQueryService), "Handle")]
    public async Task CachedReportsValidateEveryRequestAndIsolateResults(Type handlerType, Type queryType, string methodName)
    {
        MethodInfo handle = handlerType.GetMethod(methodName)!;
        Type inputType = handle.GetParameters()[0].ParameterType;
        MethodInfo queryMethod = queryType.GetMethods().Single(m => m.GetParameters()[0].ParameterType == inputType);
        Type queryResultType = queryMethod.ReturnType.GetGenericArguments()[0];
        object queryResult = CreateQueryResult(queryResultType);
        object query = DispatchProxy.Create(queryType, typeof(FakeReportQuery));
        FakeReportQuery fake = (FakeReportQuery)query;
        fake.Result = queryResult;

        IConfigurationRoot configuration = new ConfigurationBuilder().AddInMemoryCollection().Build();
        ServiceCollection services = new();
        services.AddReportPoolApplicationInjections();
        services.Configure<ReportCacheOptions>(configuration.GetSection(ReportCacheOptions.SectionName));
        services.AddSingleton(queryType, query);
        Dictionary<Type, IValidationGate> gates = new();
        foreach (Type dto in handlerType.GetMethods().Select(method => method.GetParameters()[0].ParameterType).Distinct())
        {
            IValidationGate validator = (IValidationGate)Activator.CreateInstance(typeof(GateValidator<>).MakeGenericType(dto))!;
            gates.Add(dto, validator);
            services.AddSingleton(typeof(IValidator<>).MakeGenericType(dto), validator);
        }

        using ServiceProvider provider = services.BuildServiceProvider(validateScopes: true);
        async Task<object> Read(int zone, string fromDate = "1405/01/01", int[]? usageIds = null, string? fromReading = null, string? toReading = null, int[]? zones = null)
        {
            using IServiceScope scope = provider.CreateScope();
            object handler = scope.ServiceProvider.GetRequiredService(handlerType);
            object input = Activator.CreateInstance(inputType)!;
            inputType.GetProperty("ZoneIds")!.SetValue(input, zones ?? new[] { zone });
            inputType.GetProperty("FromDateJalali")!.SetValue(input, fromDate);
            inputType.GetProperty("ToDateJalali")!.SetValue(input, "1405/03/31");
            if (input is ReadingListDetailInputDto readingList)
            {
                readingList.UsageIds = usageIds;
                readingList.FromReadingNumber = fromReading;
                readingList.ToReadingNumber = toReading;
            }
            Task task = (Task)handle.Invoke(handler, [input, CancellationToken.None])!;
            await task;
            return task.GetType().GetProperty("Result")!.GetValue(task)!;
        }

        object first = await Read(101);
        object firstHeader = Header(first);
        object firstRow = Row(first);
        firstHeader.GetType().GetProperty("ReportDateJalali")!.SetValue(firstHeader, "mutated");
        PropertyInfo? nestedValues = firstHeader.GetType().GetProperty("Values");
        object? firstNested = nestedValues is null ? null : ((IEnumerable)nestedValues.GetValue(firstHeader)!).Cast<object>().Single();
        if (firstNested is not null)
            firstNested.GetType().GetProperty("Count")!.SetValue(firstNested, 42);

        object second = await Read(101);
        Assert.Equal(1, fake.Calls);
        Assert.NotSame(firstHeader, Header(second));
        Assert.NotSame(firstRow, Row(second));
        Assert.Equal(DateTime.Now.ToShortPersianDateString(), Header(second).GetType().GetProperty("ReportDateJalali")!.GetValue(Header(second)));
        if (firstNested is not null)
        {
            object secondNested = ((IEnumerable)nestedValues!.GetValue(Header(second))!).Cast<object>().Single();
            Assert.NotSame(firstNested, secondNested);
            Assert.Equal(0, secondNested.GetType().GetProperty("Count")!.GetValue(secondNested));
        }

        await Read(102);
        Assert.Equal(2, fake.Calls);
        gates[inputType].Allow = false;
        await Assert.ThrowsAsync<CustomValidationException>(() => Read(101));
        Assert.Equal(2, fake.Calls);
        gates[inputType].Allow = true;

        if (inputType == typeof(ReadingListDetailInputDto))
        {
            await Read(101, usageIds: []);
            Assert.Equal(2, fake.Calls);
            await Read(101, usageIds: [1, 2], zones: [101, 102]);
            await Read(101, usageIds: [2, 1, 1], zones: [102, 101, 101]);
            Assert.Equal(3, fake.Calls);
            await Read(101, usageIds: [2]);
            await Read(101, fromDate: "1405/01/02");
            await Read(101, fromReading: "100", toReading: "200");
            await Read(101, fromReading: "101", toReading: "200");
            Assert.Equal(7, fake.Calls);
        }
        int callsBeforeDisable = fake.Calls;
        configuration["ReportCache:Enabled"] = "false";
        configuration.Reload();
        await Read(101);
        await Read(101);
        Assert.Equal(callsBeforeDisable + 2, fake.Calls);
    }

    private static object Header(object report) => report.GetType().GetProperty("ReportHeader")!.GetValue(report)!;

    private static object Row(object report) => ((IEnumerable)report.GetType().GetProperty("ReportData")!.GetValue(report)!).Cast<object>().Single();

    private static object CreateQueryResult(Type resultType)
    {
        Type[] arguments = resultType.GetGenericArguments();
        if (arguments.Length == 1)
        {
            object row = Activator.CreateInstance(arguments[0])!;
            row.GetType().GetProperty("UsageTitle")?.SetValue(row, "usage");
            Array rows = Array.CreateInstance(arguments[0], 1);
            rows.SetValue(row, 0);
            return rows;
        }

        object header = Activator.CreateInstance(arguments[0])!;
        PropertyInfo? values = header.GetType().GetProperty("Values");
        if (values is not null)
        {
            Type valueType = values.PropertyType.GetGenericArguments()[0];
            Array nested = Array.CreateInstance(valueType, 1);
            nested.SetValue(Activator.CreateInstance(valueType), 0);
            values.SetValue(header, nested);
        }
        Array data = Array.CreateInstance(arguments[1], 1);
        data.SetValue(Activator.CreateInstance(arguments[1]), 0);
        return Activator.CreateInstance(resultType, "report", header, data)!;
    }

    public interface IValidationGate
    {
        bool Allow { get; set; }
    }

    public sealed class GateValidator<T> : AbstractValidator<T>, IValidationGate
    {
        public bool Allow { get; set; } = true;

        public GateValidator() => RuleFor(input => input).Must(_ => Allow).WithMessage("Invalid input");
    }

    public class FakeReportQuery : DispatchProxy
    {
        public object Result { get; set; } = null!;
        public int Calls { get; private set; }

        protected override object Invoke(MethodInfo? targetMethod, object?[]? args)
        {
            Calls++;
            Type resultType = targetMethod!.ReturnType.GetGenericArguments()[0];
            return typeof(Task).GetMethod(nameof(Task.FromResult))!.MakeGenericMethod(resultType).Invoke(null, [Result])!;
        }
    }
}
