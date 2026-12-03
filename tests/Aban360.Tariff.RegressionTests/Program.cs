using System.Reflection;
using Aban360.ClaimPool.Domain.Constants;
using Aban360.OldCalcPool.Domain.Features.Processing.Dto.Commands;
using Aban360.OldCalcPool.Domain.Features.Processing.Dto.Queries.Output;
using Aban360.OldCalcPool.Domain.Features.Rules.Dto.Queries;

public sealed class SewageDiscountTests
{
    private static readonly Assembly tariffAssembly = typeof(Aban360.OldCalcPool.Application.Features.Processing.Services.IBillGenerationService).Assembly;
    private static readonly CustomerInfoOutputDto customer = new()
    {
        BranchType = (int)BranchTypeEnum.Behzisti,
        UsageId = 1,
        DomesticUnit = 1,
        ZoneId = 131420,
        HouseholdNumber = 1,
    };

    [Xunit.Theory]
    [Xunit.InlineData("Legacy regression: zero total with positive youth and budget", "1405/03/15", 20_000, 20_000, 74_000, 200_000, 40_000, null)]
    [Xunit.InlineData("Discount equal to sewage charge", "1405/03/15", 140_000, 140_000, 74_000, 200_000, 40_000, null)]
    [Xunit.InlineData("Discount below sewage charge", "1405/03/15", 160_000, 140_000, 96_000, 200_000, 40_000, null)]
    [Xunit.InlineData("Tariff after the cutoff", "1405/03/16", 20_000, 20_000, 74_000, 200_000, 40_000, null)]
    [Xunit.InlineData("Tariff before the cutoff", "1405/03/14", 20_000, 20_000, 74_000, 200_000, 40_000, null)]
    [Xunit.InlineData("Sewage charge just below the calculated discount", "1405/03/15", 139_999, 139_999, 74_000, 200_000, 40_000, null)]
    [Xunit.InlineData("Sewage charge just above the calculated discount", "1405/03/15", 140_001, 140_000, 74_001, 200_000, 40_000, 74_000d)]
    [Xunit.InlineData("Zero sewage charge", "1405/03/15", 0, 0, 74_000, 200_000, 40_000, null)]
    [Xunit.InlineData("Partial water discount", "1405/03/15", 20_000, 20_000, 184_000, 100_000, 40_000, null)]
    [Xunit.InlineData("No water discount", "1405/03/15", 20_000, 0, 360_000, 0, 80_000, null)]
    public void SewageDiscountPreservesBillTotal(string scenario, string tariffEnd, double sewageAmount,
        double expectedSewageDiscount, double expectedNet, double waterDiscount, double expectedBudget, double? expectedItemSum)
        => Check(scenario, tariffEnd, sewageAmount, expectedSewageDiscount, expectedNet, waterDiscount, expectedBudget, expectedItemSum);

    private static void Check(string scenario, string tariffEnd, double sewageAmount, double expectedSewageDiscount, double expectedNet,
        double waterDiscount = 200_000, double expectedBudget = 40_000, double? expectedItemSum = null)
    {
        const string start = "1405/02/16";
        const double waterAmount = 200_000;
        const double monthlyConsumption = 30;
        const int allowance = 20;
        ConsumptionPartialInfo partial = new(30, 20, 10, 30, default, default, start, tariffEnd, allowance);
        ConsumptionInfo consumption = new(start, tariffEnd, 30, 30, 1, 1);
        NerkhGetDto tariff = new() { Date2 = tariffEnd };
        TariffItemResult sewage = new(sewageAmount, 0);
        double sewageDiscount = Calculate("FazelabCalculator", "CalculateDiscount",
            tariff, sewage, waterDiscount, sewageAmount, customer, partial).Summation;
        TariffItemResult budget = Calculate("BudgetCalculator", "Calculate",
            partial, customer, tariffEnd, monthlyConsumption, (double)allowance, consumption);
        double budgetDiscount = Calculate("BudgetCalculator", "CalculateDiscount",
            partial, customer, waterDiscount, budget).Summation;
        TariffItemResult youth = Calculate("JavaniJamiatCalculator", "Calculate",
            partial, customer, waterAmount, monthlyConsumption, allowance);
        double youthDiscount = Calculate("JavaniJamiatCalculator", "CalculateDiscount",
            customer, partial, youth).Summation;
        double tax = Math.Round(Calculate("TaxCalculator", "Calculate",
            new double[] { waterAmount, sewageAmount, budget.Summation }).Summation);
        double taxDiscount = Math.Round(Calculate("TaxCalculator", "CalculateDiscount",
            new double[] { waterDiscount, sewageDiscount, budgetDiscount }).Summation);

        AbBahaCalculationDetails bill = new(
            waterAmount, waterAmount, sewageAmount, budget.Allowed, budget.Disallowed, budget.Summation,
            0, 0, waterDiscount, 0, Math.Round(sewageDiscount), 0, 0, youth.Summation, tax, 0,
            0, 0, 0, youthDiscount, taxDiscount, budgetDiscount, [], [], [],
            consumption, new MeterInfoOutputDto(), customer, 0, 0);

        if (bill.SumItems == 0 && bill.JavaniAmount > 0 && bill.SumBoodje > 0)
        {
            throw new InvalidOperationException(
                $"{scenario}: rejected zero total with youth {bill.JavaniAmount}, budget {bill.SumBoodje}, " +
                $"and sewage discount {sewageDiscount} on a charge of {sewageAmount}.");
        }

        double netItems = bill.AbBahaAmount + bill.FazelabAmount + bill.SumBoodje + bill.JavaniAmount + bill.MaliatAmount;
        if (sewageDiscount != expectedSewageDiscount || bill.SumItems != expectedNet ||
            bill.JavaniAmount != 30_000 || bill.SumBoodje != expectedBudget || netItems != (expectedItemSum ?? expectedNet))
        {
            throw new InvalidOperationException(
                $"{scenario}: expected discount {expectedSewageDiscount} and net {expectedNet}, " +
                $"got discount {sewageDiscount}, net {bill.SumItems}, item sum {netItems}, " +
                $"youth {bill.JavaniAmount}, budget {bill.SumBoodje}.");
        }

        Console.WriteLine($"PASS {scenario}: discount {sewageDiscount}, net {bill.SumItems}");
    }

    private static TariffItemResult Calculate(string calculator, string method, params object[] args)
    {
        Type type = tariffAssembly.GetType(
            $"Aban360.OldCalcPool.Application.Features.Processing.ItemCalculators.{calculator}", throwOnError: true)!;
        object instance = Activator.CreateInstance(type, nonPublic: true)!;
        return (TariffItemResult)type.GetMethod(method)!.Invoke(instance, args)!;
    }
}
