using System.Data;
using System.Reflection;
using System.Text.Json;
using Aban360.SystemPool.Application.Features.Settings.Services;
using Aban360.SystemPool.Domain.Features.Settings.Exceptions;
using Aban360.CalculationPool.Application.Features.MeterReading.Services;
using Aban360.CalculationPool.Domain.Constants;
using Aban360.CalculationPool.Domain.Features.MeterReading.Dtos.Commands;
using Aban360.CalculationPool.Domain.Features.MeterReading.Dtos.Queries;
using Aban360.CalculationPool.Persistence.Features.MeterReading.Commands.Implementations;
using Aban360.CalculationPool.Persistence.Features.MeterReading.Queries.Implementations;
using Aban360.Common.Enums;
using Aban360.Common.Exceptions;
using Aban360.Common.BaseEntities;
using Aban360.OldCalcPool.Domain.Features.Db70.Dto.Queries;
using Aban360.OldCalcPool.Domain.Features.Processing.Dto.Commands;
using Aban360.OldCalcPool.Domain.Features.Processing.Dto.Queries.Output;
using Aban360.OldCalcPool.Persistence.Features.Processing.Commands.Implementations;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Configuration;
using Xunit;

public sealed class BatchBillMappingTests
{
    [Theory]
    [InlineData(CounterStateCodeEnum.Common, 12_345)]
    [InlineData(CounterStateCodeEnum.Close, 0)]
    [InlineData(CounterStateCodeEnum.Block, 0)]
    public async Task TheSeasonalChargeAgreesBetweenRegionalBillAndWarehouse(CounterStateCodeEnum state, int expected)
    {
        IMeterFlowService service = CreateService();
        MeterReadingDetailDataOutputDto reading = new()
        {
            ZoneId = 131302, CustomerNumber = 42, BillId = "1234567890123", CurrentCounterStateCode = (short)state,
            PreviousDateJalali = "1405/01/01", CurrentDateJalali = "1405/02/01", ZaribFasl = 12_345, HouseholdNumber = 3,
            SumItems = 0, AbonFas = 0, FasBaha = 0, AbBaha = 0, Ztadil = 0, Consumption = 0,
            Shahrdari = 0, AbonAb = 0, MonthlyConsumption = 0, ZaribD = 0, DiscountSum = 0,
            Bodjeh = 0, ChkKarbari = 0, Avarez = 0,
        };
        BedBesCreateDto regional = await Invoke<Task<BedBesCreateDto>>(service, "CalculationConfirmationGetBedBes", reading, string.Empty);
        ICollection<BillInsertDto> warehouse = await Invoke<Task<ICollection<BillInsertDto>>>(service,
            "CalculationConfirmationGetBillsInsertDto", new[] { regional }, Array.Empty<KasrHaDto>());

        Assert.Equal(expected, regional.ZaribFasl);
        Assert.Equal(expected, Assert.Single(warehouse).Item11);
        Assert.Equal(3m, regional.TedKhane);
        Assert.Equal(3, Assert.Single(warehouse).HouseholdCount);
        using RecordingConnection connection = new(new SqlRecording());
        using IDbTransaction transaction = connection.BeginTransaction();
        using DataTable bulk = new BillCommandService(connection, transaction).ToDataTable(warehouse);
        Assert.Equal(3, bulk.Rows[0]["HouseholdCount"]);

    }

    [Fact]
    public async Task EachWarehouseBillGetsOnlyItsOwnDiscountAndFinancialValuesAreIdentical()
    {
        IMeterFlowService service = CreateService();
        BedBesCreateDto original = new()
        {
            Town = 131302, Radif = 42, Barge = 918, Baha = 123450, Pard = 200000, Jam = 200500,
            AbBaha = 100000, FasBaha = 15000, ZaribFasl = 8450, ShGhabs1 = "1234567890123",
        };
        BedBesCreateDto second = original with { Barge = 919 };
        BedBesCreateDto third = original with { Barge = 920 };
        MeterReadingDetailDataOutputDto reading = new()
        {
            ZoneId = 131302, CustomerNumber = 42, Consumption = 1, DiscountSum = 55,
            AbBahaDiscount = 1, HotSeasonDiscount = 2, HotSeasonFazelabDiscount = 3, FazelabDiscount = 4,
            AbonmanAbDiscount = 5, AbonmanFazelabDiscount = 6, AvarezDiscount = 7, JavaniDiscount = 8,
            BoodjeDiscount = 9, MaliatDiscount = 10,
        };
        KasrHaDto firstDiscount = Invoke<KasrHaDto>(service, "CalculationConfirmationGerKasrHa", reading, original);
        KasrHaDto secondDiscount = firstDiscount with { Barge = second.Barge, AbBaha = 101, Baha = 155 };
        Assert.Equal(55m, firstDiscount.Baha);
        Assert.Equal(7m, firstDiscount.FasBaha);
        Assert.Equal(2m, firstDiscount.ZaribFasl);

        BedBesCreateDto fourth = original with { Barge = 921 };
        reading.HotSeasonFazelabDiscount = reading.AbonmanFazelabDiscount;
        KasrHaDto legacyDiscount = Invoke<KasrHaDto>(service, "CalculationConfirmationGerKasrHa", reading, fourth);
        Assert.Equal(55m, legacyDiscount.Baha);
        Assert.Equal(0m, legacyDiscount.FasBaha);
        Assert.Equal(0m, legacyDiscount.AbonFas);

        BedBesCreateDto[] regional = [original, second, third, fourth];
        ICollection<BillInsertDto> baseline = await Invoke<Task<ICollection<BillInsertDto>>>(service,
            "CalculationConfirmationGetBillsInsertDto", regional, Array.Empty<KasrHaDto>());
        ICollection<BillInsertDto> discounted = await Invoke<Task<ICollection<BillInsertDto>>>(service,
            "CalculationConfirmationGetBillsInsertDto", regional, new[] { secondDiscount, legacyDiscount, firstDiscount });

        using RecordingConnection connection = new(new SqlRecording());
        using IDbTransaction transaction = connection.BeginTransaction();
        BillCommandService command = new(connection, transaction);
        using DataTable before = command.ToDataTable(baseline);
        using DataTable after = command.ToDataTable(discounted);
        Assert.Equal(4, after.Rows.Count);
        Assert.Equal(new long[] { 1, 7, 5, 6, 10, 0, 0, 0, 0, 8, 2, 0, 0, 0, 0, 9, 0, 7 },
            Enumerable.Range(1, 18).Select(item => (long)after.Rows[0][$"ItemOff{item}"]));
        Assert.Equal(101L, after.Rows[1]["ItemOff1"]);
        Assert.All(Enumerable.Range(1, 18), item =>
        {
            Assert.Equal(0L, after.Rows[2][$"ItemOff{item}"]);
            Assert.Equal(0L, after.Rows[3][$"ItemOff{item}"]);
        });
        foreach (string column in Enumerable.Range(1, 18).Select(item => $"Item{item}").Concat(["SumItems", "Payable", "PreDebt"]))
            Assert.Equal(before.Rows.Cast<DataRow>().Select(row => row[column]), after.Rows.Cast<DataRow>().Select(row => row[column]));

        await Assert.ThrowsAsync<ArgumentException>(() => Invoke<Task<ICollection<BillInsertDto>>>(service,
            "CalculationConfirmationGetBillsInsertDto", regional, new[] { firstDiscount, firstDiscount }));
    }

    [Fact]
    public void RecalculationStoresEveryDiscountColumnAndClearsPreviousDetailsForZeroResult()
    {
        IMeterFlowService service = CreateService();
        MeterReadingDetailDataOutputDto reading = new() { Id = 42 };
        AbBahaCalculationDetails calculation = new()
        {
            SumItems = 1000, SumItemsBeforeDiscount = 1055, DiscountSum = 55, Consumption = 90, MonthlyConsumption = 30,
            AbBahaDiscount = 1, HotSeasonDiscount = 2, HotSeasonFazelabDiscount = 3, FazelabDiscount = 4,
            AbonmanAbDiscount = 5, AbonmanFazelabDiscount = 6, AvarezDiscount = 7, JavaniDiscount = 8,
            BoodjeDiscount = 9, MaliatDiscount = 10,
        };
        MeterReadingWithAbBahaResultUpdateDto update = Invoke<MeterReadingWithAbBahaResultUpdateDto>(
            service, "InitialCalculationGetMeterReadingDetail", reading, calculation);
        using RecordingConnection connection = new(new SqlRecording());
        using IDbTransaction transaction = connection.BeginTransaction();
        MeterReadingDetailCommandService command = new(connection, transaction);
        using DataTable rows = command.ToDataTable([update, new MeterReadingWithAbBahaResultUpdateDto(43, 0, 0, 0, 0, 0)]);
        MeterReadingDetailQueryService queryService = new(new ConfigurationBuilder().Build());
        string projection = Invoke<string>(queryService, "GetWithFlowImportedIdQuery", false);
        string[] fields =
        [
            "AbBahaDiscount", "HotSeasonDiscount", "HotSeasonFazelabDiscount", "FazelabDiscount", "AbonmanAbDiscount",
            "AbonmanFazelabDiscount", "AvarezDiscount", "JavaniDiscount", "BoodjeDiscount", "MaliatDiscount",
        ];
        for (int i = 0; i < fields.Length; i++)
        {
            Assert.Equal((decimal)i + 1, rows.Rows[0][fields[i]]);
            Assert.Equal(0m, rows.Rows[1][fields[i]]);
            Assert.Contains($"m.{fields[i]},", projection);
        }
        Assert.Equal(1000d, rows.Rows[0]["SumItems"]);
        Assert.Equal(1055d, rows.Rows[0]["SumItemsBeforeDiscount"]);
        Assert.Equal(55d, rows.Rows[0]["DiscountSum"]);
        Assert.Equal(90d, rows.Rows[0]["Consumption"]);
        Assert.Equal(30d, rows.Rows[0]["MonthlyConsumption"]);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task RepeatedConfirmationDoesNotStartAnotherIssue(bool completed)
    {
        MeterReadingCheckedOutputDto published = new(20, MeterFlowStepEnum.CalculationConfirmed, string.Empty);
        IMeterFlowService service = CreateService(new IdempotentOperationResultDto
        {
            Status = completed ? IdempotentOperationStatusEnum.Completed : IdempotentOperationStatusEnum.Processing,
            ResponseJson = completed ? JsonSerializer.Serialize(published) : null,
        });
        if (completed)
            Assert.Equal(published, await service.CalculationConfirmationAsync(19, Guid.NewGuid(), CancellationToken.None));
        else
            await Assert.ThrowsAsync<IdempotentOperationInProgressException>(() => service.CalculationConfirmationAsync(19, Guid.NewGuid(), CancellationToken.None));
    }

    [Fact]
    public async Task DisabledBatchIssuanceStopsConfirmationBeforeAnyOtherDependency()
    {
        IMeterFlowService service = CreateService(batchEnabled: false);
        await Assert.ThrowsAsync<BillIssuanceDisabledException>(
            () => service.CalculationConfirmationAsync(19, Guid.NewGuid(), CancellationToken.None));
        await Assert.ThrowsAsync<BillIssuanceDisabledException>(
            () => service.MeterReadingCalculationConfirmThenSendSmsAsync(19, Guid.NewGuid(), CancellationToken.None));
    }

    private static IMeterFlowService CreateService(IdempotentOperationResultDto? operation = null, bool batchEnabled = true)
    {
        Type type = typeof(IMeterFlowService).Assembly.GetTypes().Single(candidate =>
            candidate is { IsClass: true, IsAbstract: false } && typeof(IMeterFlowService).IsAssignableFrom(candidate));
        ConstructorInfo constructor = type.GetConstructors().Single();
        return (IMeterFlowService)constructor.Invoke(constructor.GetParameters().Select(Resolve).ToArray());

        object Resolve(ParameterInfo parameter)
        {
            Type contract = parameter.ParameterType;
            if (contract == typeof(IHttpContextAccessor)) return new HttpContextAccessor();
            if (contract == typeof(IConfiguration)) return new ConfigurationBuilder().Build();
            if (contract == typeof(IBillIssuanceSettingsService))
                return BillingQueryStub.For(contract, _ => batchEnabled
                    ? Task.CompletedTask
                    : Task.FromException(new BillIssuanceDisabledException("Disabled")));
            return BillingQueryStub.For(contract, method =>
            {
                if (operation is not null)
                    return method.Name == "TryBegin" ? Task.FromResult(operation) : throw new InvalidOperationException($"Unexpected retry dependency: {contract.Name}.{method.Name}");
                if (method.ReturnType == typeof(Task<IEnumerable<NumericDictionary>>))
                    return Task.FromResult<IEnumerable<NumericDictionary>>([]);
                if (method.ReturnType == typeof(Task<NumericDictionary>))
                    return Task.FromResult(new NumericDictionary { Title = "Test zone" });
                if (method.ReturnType == typeof(Task<MemberInfoGetDto>))
                    return Task.FromResult(new MemberInfoGetDto());
                if (method.ReturnType == typeof(Task<decimal>))
                    return Task.FromResult(123m);
                if (method.ReturnType == typeof(Task<IEnumerable<CounterStateCodeDto>>))
                    return Task.FromResult<IEnumerable<CounterStateCodeDto>>([]);
                throw new InvalidOperationException($"Unexpected test dependency: {contract.Name}.{method.Name}");
            });
        }
    }

    private static T Invoke<T>(object instance, string method, params object[] arguments) =>
        (T)instance.GetType().GetMethod(method, BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(instance, arguments)!;
}
