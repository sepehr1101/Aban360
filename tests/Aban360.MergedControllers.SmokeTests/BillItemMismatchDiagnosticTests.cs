using System.Data;
using System.Reflection;
using System.Text.RegularExpressions;
using Aban360.CalculationPool.Application.Features.MeterReading.Services;
using Aban360.CalculationPool.Domain.Features.MeterReading.Dtos.Commands;
using Aban360.CalculationPool.Domain.Features.MeterReading.Dtos.Queries;
using Aban360.CalculationPool.Persistence.Features.MeterReading.Commands.Implementations;
using Aban360.Common.Enums;
using Aban360.OldCalcPool.Domain.Features.Processing.Dto.Commands;
using Aban360.OldCalcPool.Domain.Features.Processing.Dto.Queries.Output;
using Aban360.OldCalcPool.Persistence.Features.Processing.Commands.Implementations;
using Xunit;

// Diagnostic characterization of current defects; assertions describe the broken behaviour, not desired behaviour.
// This suite uses actual production calculation and mapping methods. MERGE assignments are replayed in memory;
// it does not connect to a real SQL Server or assert the cause of any particular historical database record.
public sealed class BillItemMismatchDiagnosticTests
{
    [Theory]
    [InlineData("sample-shaped zero", 19000, 1200, 0, 0, 0, 20200, false)]
    [InlineData("unchanged control", 19000, 1200, 19000, 1200, 0, 0, false)]
    [InlineData("recalculation reduced", 30000, 2000, 10000, 500, 30000, 21500, false)]
    [InlineData("recalculation increased", 10000, 500, 30000, 2000, 30000, -21500, false)]
    [InlineData("discounted unchanged control", 19000, 1200, 19000, 1200, 30000, 0, false)]
    [InlineData("sample-shaped with discount, current projection", 19000, 1200, 0, 0, 43890, 20200, false)]
    [InlineData("sample-shaped with discount, historical projection", 19000, 1200, 0, 0, 43890, 20200, true)]
    public async Task RecalculationAndConfirmationReproduceStaleNetItems(string scenario, int oldYouth,
        int oldBudget, int newYouth, int newBudget, int discountTotal, int expectedDiff, bool historicalProjection)
    {
        IMeterFlowService service = CreateService();
        MeterReadingDetailDataOutputDto reading = Reading(oldYouth, oldBudget);
        AbBahaCalculationDetails recalculation = new()
        {
            SumItems = newYouth + newBudget, SumItemsBeforeDiscount = newYouth + newBudget + discountTotal,
            DiscountSum = discountTotal, AbBahaDiscount = discountTotal, Consumption = 19, MonthlyConsumption = 11.18,
            JavaniAmount = newYouth, SumBoodje = newBudget,
        };
        MeterReadingWithAbBahaResultUpdateDto update = Invoke<MeterReadingWithAbBahaResultUpdateDto>(service,
            "InitialCalculationGetMeterReadingDetail", reading, recalculation);
        using IDbConnection connection = CreateRecordingConnection();
        using IDbTransaction transaction = connection.BeginTransaction();
        using DataTable updateRows = new MeterReadingDetailCommandService(connection, transaction).ToDataTable([update]);
        string source = ReadProductionCommandSource();
        Match[] assignments = Regex.Matches(source, @"target\.(\w+)\s*=\s*source\.(\w+)").Cast<Match>().Where(m => m.Groups[1].Value != "Id").ToArray();
        Assert.Equal(15, assignments.Length);
        foreach (Match assignment in assignments)
        {
            PropertyInfo target = typeof(MeterReadingDetailDataOutputDto).GetProperty(assignment.Groups[1].Value)!;
            Type type = Nullable.GetUnderlyingType(target.PropertyType) ?? target.PropertyType;
            target.SetValue(reading, Convert.ChangeType(updateRows.Rows[0][assignment.Groups[2].Value], type));
        }
        if (historicalProjection)
        {
            // Historic GetWithFlowImportedIdQuery projected DiscountSum but none of the ten details.
            // Replaying the missing projection leaves those DTO properties at their default zero.
            reading.AbBahaDiscount = 0;
        }
        Assert.Equal((decimal)oldYouth, reading.ZaribD);
        Assert.Equal((decimal)oldBudget, reading.Bodjeh);
        (BedBesCreateDto bed, KasrHaDto? discount, DataRow row) = await Confirm(service, reading);
        Assert.Equal(expectedDiff, NetItems(row) - (long)row["SumItems"]);
        Assert.Equal((decimal)expectedDiff, bed.ZaribD + bed.Bodjeh - bed.Baha);
        Assert.Equal((long)(oldYouth + oldBudget), NetItems(row));
        Assert.Equal((long)(newYouth + newBudget), (long)row["SumItems"]);
        Assert.Equal(historicalProjection ? 0L : (long)discountTotal, DiscountItems(row));
        Console.WriteLine($"REPLAY {scenario}: regional={bed.ZaribD + bed.Bodjeh}/{bed.Baha}; warehouse={NetItems(row)}/{row["SumItems"]}; diff={expectedDiff}; discount={DiscountItems(row)}; gross={reading.SumItemsBeforeDiscount}");
    }

    [Theory]
    [InlineData(0, 0, 0)]
    [InlineData(100000, 100000, 100000)]
    [InlineData(100000, 99999, 0)]
    [InlineData(100000, 0, 0)]
    [InlineData(100000, 100001, 0)]
    public async Task ConfirmationErasesDiscountDetailsOnAnyDifference(int discountTotal, int detail, int expected)
    {
        IMeterFlowService service = CreateService();
        MeterReadingDetailDataOutputDto reading = Reading(19000, 1200);
        reading.DiscountSum = discountTotal;
        reading.AbBahaDiscount = detail;
        (BedBesCreateDto bed, KasrHaDto? discount, DataRow row) = await Confirm(service, reading);
        Assert.Equal((decimal)discountTotal, bed.KasrHa);
        Assert.Equal(discountTotal > 0, discount is not null);
        if (discount is not null) Assert.Equal((decimal)discountTotal, discount.Baha);
        Assert.Equal((long)expected, DiscountItems(row));
        Assert.Equal(0L, NetItems(row) - (long)row["SumItems"]); // erasure alone does not alter amount
        Console.WriteLine($"DISCOUNT total={discountTotal}; supplied detail={detail}; regional discount={discount?.Baha ?? 0}; warehouse itemized={DiscountItems(row)}; net diff=0");
    }

    [Theory]
    [InlineData("balanced", 50000, 50000, 0)]
    [InlineData("overdiscount partial", 50000, 55000, 5000)]
    [InlineData("overdiscount zero", 50000, 70200, 20200)]
    [InlineData("one-rial remainder", 50001, 50000, -1)]
    public void ActualCalculationConstructorReproducesNonAdditivity(string scenario, int sewage, int sewageDiscount, int expectedDiff)
    {
        const int water = 100000, youth = 19000, budget = 1200;
        CustomerInfoOutputDto customer = new() { BranchType = 7, UsageId = 1, DomesticUnit = 1, ZoneId = 132111 };
        ConsumptionInfo consumption = new("1405/07/11", "1405/09/02", 19, 51, 1, 1);
        AbBahaCalculationDetails result = new(water, water, sewage, budget, 0, budget, 0, 0,
            water, 0, sewageDiscount, 0, 0, youth, 0, 0, 0, 0, 0, 0, 0, 0,
            [], [], [], consumption, new MeterInfoOutputDto(), customer, 0, 0);
        double items = result.AbBahaAmount + result.FazelabAmount + result.SumBoodje + result.JavaniAmount;
        Assert.Equal((double)expectedDiff, items - result.SumItems);
        Console.WriteLine($"CALC {scenario}: gross={result.SumItemsBeforeDiscount}; discount={result.DiscountSum}; items={items}; SumItems={result.SumItems}; diff={items - result.SumItems}");
    }

    private static MeterReadingDetailDataOutputDto Reading(int youth, int budget) => new()
    {
        Id = 42, ZoneId = 132111, CustomerNumber = 420, BillId = "1234567890123", BranchTypeId = 7,
        CurrentCounterStateCode = (short)CounterStateCodeEnum.Common, PreviousDateJalali = "1405/07/11",
        CurrentDateJalali = "1405/09/02", PreviousNumber = 3844, CurrentNumber = 3863,
        SumItems = youth + budget, SumItemsBeforeDiscount = youth + budget, DiscountSum = 0,
        AbonFas = 0, FasBaha = 0, AbBaha = 0, Ztadil = 0, Consumption = 19, Shahrdari = 0,
        AbonAb = 0, MonthlyConsumption = 11.18, ZaribD = youth, Bodjeh = budget, ChkKarbari = 0,
        Avarez = 0, ZaribFasl = 0,
    };

    private static async Task<(BedBesCreateDto, KasrHaDto?, DataRow)> Confirm(IMeterFlowService service, MeterReadingDetailDataOutputDto reading)
    {
        (ICollection<BedBesCreateDto> beds, ICollection<KasrHaDto> discounts) = await Invoke<Task<(ICollection<BedBesCreateDto>, ICollection<KasrHaDto>)>>(service,
            "CalculationConfirmationGetBedBesAndKasrHaDto", new[] { reading }, CancellationToken.None);
        ICollection<BillInsertDto> bills = await Invoke<Task<ICollection<BillInsertDto>>>(service, "CalculationConfirmationGetBillsInsertDto", beds, discounts);
        using IDbConnection connection = CreateRecordingConnection();
        using IDbTransaction transaction = connection.BeginTransaction();
        DataTable data = new BillCommandService(connection, transaction).ToDataTable(bills);
        return (Assert.Single(beds), discounts.SingleOrDefault(), data.Rows[0]);
    }

    private static string ReadProductionCommandSource()
    {
        DirectoryInfo? directory = new(AppContext.BaseDirectory);
        const string relative = "Aban360.CalculationPool/Persistence/Features/MeterReading/Commands/Implementations/MeterReadingDetailCommandService.cs";
        while (directory is not null)
        {
            string candidate = Path.Combine(directory.FullName, relative);
            if (File.Exists(candidate)) return File.ReadAllText(candidate);
            directory = directory.Parent;
        }
        throw new FileNotFoundException(relative);
    }

    private static IDbConnection CreateRecordingConnection()
    {
        Assembly assembly = typeof(BatchBillMappingTests).Assembly;
        object state = Activator.CreateInstance(assembly.GetType("SqlRecording", true)!, nonPublic: true)!;
        return (IDbConnection)assembly.GetType("SqlRecording", true)!.GetField("Connection")!.GetValue(state)!;
    }

    private static long NetItems(DataRow row) => Enumerable.Range(1, 18).Sum(i => (long)row[$"Item{i}"]);
    private static long DiscountItems(DataRow row) => Enumerable.Range(1, 18).Sum(i => (long)row[$"ItemOff{i}"]);
    private static IMeterFlowService CreateService() => (IMeterFlowService)typeof(BatchBillMappingTests).GetMethod("CreateService", BindingFlags.Static | BindingFlags.NonPublic)!.Invoke(null, [null, true])!;
    private static T Invoke<T>(object instance, string method, params object[] arguments) => (T)instance.GetType().GetMethod(method, BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(instance, arguments)!;
}


