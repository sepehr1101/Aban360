using System.Reflection;
using System.Runtime.CompilerServices;
using Aban360.CalculationPool.Application.Features.MeterReading.Handlers.Commands.Creata.Contracts;
using Aban360.CalculationPool.Application.Features.MeterReading.Validations;
using Aban360.CalculationPool.Application.Features.TestTariff.Validations;
using Aban360.CalculationPool.Domain.Constants;
using Aban360.CalculationPool.Domain.Features.Bill.Dtos.Commands;
using Aban360.CalculationPool.Domain.Features.MeterReading.Dtos.Commands;
using Aban360.CalculationPool.Domain.Features.MeterReading.Dtos.Queries;
using Aban360.Common.ApplicationUser;
using Aban360.Common.Exceptions;
using Aban360.Common.Literals;
using Aban360.MeterPool.Application.Features.Reading.Services;
using Aban360.MeterPool.Domain.Features.Reading.Dtos.Commands;
using Aban360.OldCalcPool.Application.Features.Processing.Validations;
using Aban360.OldCalcPool.Domain.Features.Processing.Dto.Commands;
using Aban360.OldCalcPool.Domain.Features.Processing.Dto.Queries.Input;
using FluentValidation;
using FluentValidation.Results;
using Xunit;

public sealed class NegativeMeterNumberTests
{
    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(4)]
    [InlineData(5)]
    [InlineData(6)]
    [InlineData(7)]
    [InlineData(8)]
    public void BillValidatorsRejectNegativeNumbersRegardlessOfState(int state)
    {
        GenerateBillValidator issue = new();
        FreeGenerateBillValidator free = new();
        GenerateBillInputDto individual = new() { BillId = "1234567890123", CounterStateCode = state, MeterNumber = -1 };
        FreeGenerateBillInputDto manual = new()
        {
            BillId = individual.BillId, CounterStateCode = state, CurrentMeterNumber = -1, PreviousMeterNumber = 100,
            CurrentDateJalali = "1405/02/01", PreviousDateJalali = "1405/01/01"
        };
        AssertNegative(issue.Validate(individual), nameof(individual.MeterNumber));
        AssertNegative(free.Validate(manual), nameof(manual.CurrentMeterNumber));
        AssertNegative(free.Validate(manual with { CurrentMeterNumber = 120, PreviousMeterNumber = -1 }), nameof(manual.PreviousMeterNumber));
        Assert.True(issue.Validate(individual with { MeterNumber = 120 }).IsValid);
        Assert.True(free.Validate(manual with { CurrentMeterNumber = 120, PreviousMeterNumber = 0 }).IsValid);
    }

    [Fact]
    public void OtherValidatorsRejectNegativesButPreserveNullAndZeroRules()
    {
        NowGenerateBillValidator now = new();
        AssertNegative(now.Validate(new NowGenerateBillInputDto { BillId = "1234567890123", MobileNumber = "09131234567", CurrentMeterNumber = -1 }), "CurrentMeterNumber");
        MeterReadingDetailUpdateValidator edit = new();
        AssertNegative(edit.Validate(new MeterReadingDetailUpdateDto { Id = 1, CurrentNumber = -1 }), "CurrentNumber");
        Assert.True(edit.Validate(new MeterReadingDetailUpdateDto { Id = 1, CurrentNumber = null }).IsValid);
        Assert.True(edit.Validate(new MeterReadingDetailUpdateDto { Id = 1, CurrentNumber = 0 }).IsValid);
        MeterChangeValidator replacement = new();
        MeterChangeInputDto meter = new() { BillId = "1234567890123", MeterNumber = -1, BodySerial = "A123", MeterChangeDateJalali = "1405/01/01", ChangeCauseId = 1 };
        AssertNegative(replacement.Validate(meter), "MeterNumber");
        meter.MeterNumber = 0;
        Assert.DoesNotContain(replacement.Validate(meter).Errors, error => error.PropertyName == "MeterNumber");
        TariffCalculationValidator test = new();
        TariffTestInput tariff = new() { BillId = "1234567890123", PreviousReadingDate = "1404/01/01", CurrentReadingDate = "1404/02/01", PreviousReadingNumber = -2, CurrentReadingNumber = -1 };
        AssertNegative(test.Validate(tariff, options => options.IncludeProperties("PreviousReadingNumber")), "PreviousReadingNumber");
        AssertNegative(test.Validate(tariff, options => options.IncludeProperties("CurrentReadingNumber")), "CurrentReadingNumber");
        TariffCalculationImaginaryValidator imaginary = new();
        TariffTestImaginaryInput input = new() { PreviousWaterMeterNumber = -2, CurrentWaterMeterNumber = -1, PreviousWaterMeterDate = "1404/01/01", CurrentWaterMeterDate = "1404/02/01" };
        AssertNegative(imaginary.Validate(input, options => options.IncludeProperties("PreviousWaterMeterNumber")), "PreviousWaterMeterNumber");
        AssertNegative(imaginary.Validate(input, options => options.IncludeProperties("CurrentWaterMeterNumber")), "CurrentWaterMeterNumber");
    }

    [Theory]
    [InlineData(0, -1, 100)]
    [InlineData(3, -1, 100)]
    [InlineData(4, -1, 100)]
    [InlineData(5, 0, -1)]
    [InlineData(6, -1, -1)]
    public async Task ImportedNegativeReadingIsExcludedWithoutRejectingOtherRows(int state, int current, int previous)
    {
        IMeterReadingCreateBaseHandler importer = CreateImporter();
        AppUserManual user = new();
        MeterReadingDetailCreateDto invalid = new() { BillId = "1234567890001", PreviousDateJalali = "1405/01/01", CurrentDateJalali = "1405/02/01", CurrentCounterStateCode = (short)state, CurrentNumber = current, PreviousNumber = previous };
        MeterReadingDetailCreateDto valid = invalid with { BillId = "1234567890002", CurrentCounterStateCode = 4, CurrentNumber = 0, PreviousNumber = 100 };
        MeterReadingDetailCreateDto[] result = (await importer.GetReadingDetailCreateFinal([invalid, valid], user, CancellationToken.None)).ToArray();
        Assert.Equal(2, result.Length);
        Assert.Equal(user.UserId, result[0].ExcludedByUserId);
        Assert.Equal((int)ExcludedCauseEnum.Error, result[0].ExcludedCauseId);
        Assert.Equal(ExceptionLiterals.InvalidNegativeMeterNumber, result[0].ExcludedCauseTitle);
        Assert.Equal(0d, result[0].SumItems);
        Assert.Equal(current, result[0].CurrentNumber);
        Assert.Null(result[1].ExcludedByUserId);
    }

    [Theory]
    [InlineData(-1, 100, -1, true)]
    [InlineData(70, 100, 100, false)]
    [InlineData(70, -5, -5, true)]
    public void ImportMappingDoesNotHideNegativePreviousNumber(int filePrevious, int storedPrevious, int expected, bool invalid)
    {
        IMeterReadingCreateBaseHandler importer = CreateImporter();
        MeterReadingFileDetail file = importer.CreateMeterReading(131302, 42, "123456", 1, 4, "1405/01/01", "1405/02/01", filePrevious, 0, Guid.NewGuid());
        CustomersInfoGetDto customers = new([new MembersInfo { CustomerNumber = 42, ZoneId = 131302, BillId = "1234567890001" }],
            [new LatestBedBesConsumptionInfo { CustomerNumber = 42, ZoneId = 131302, LastMeterNumber = storedPrevious, LastMeterDateJalali = "1405/01/01" }], []);
        MeterReadingDetailCreateDto result = Assert.Single(importer.GetReadingMeterDetails([file], customers, 1));
        Assert.Equal(expected, result.PreviousNumber);
        Assert.Equal(invalid, result.PreviousNumber < 0);
    }

    [Theory]
    [InlineData(-1, 100)]
    [InlineData(100, -1)]
    public async Task NonReadImportRejectsNegativeNumbersBeforeCalculation(int current, int previous)
    {
        IMeterReadingCreateBaseHandler importer = CreateImporter();
        AppUserManual user = new();
        MeterReadingDetailCreateDto reading = new() { CurrentNumber = current, PreviousNumber = previous };
        MeterReadingDetailCreateDto result = Assert.Single(await importer.GetReadingDetailCreateFinalNonRead([reading], new FileCreateDto(), user, CancellationToken.None));
        Assert.Equal(user.UserId, result.ExcludedByUserId);
        Assert.Equal(ExceptionLiterals.InvalidNegativeMeterNumber, result.ExcludedCauseTitle);
    }

    [Theory]
    [InlineData(null, -1, 100)]
    [InlineData(3, -1, 100)]
    [InlineData(5, 100, -1)]
    [InlineData(6, -1, -1)]
    public void EngineValidationRejectsNegativeBeforeCalculation(int? state, int current, int previous)
    {
        Type type = typeof(GenerateBillValidator).Assembly.GetTypes().Single(t => t.Name == "TariffValidator");
        MethodInfo method = type.GetMethod("ValidateCounterStateCode", BindingFlags.Static | BindingFlags.NonPublic)!;
        TargetInvocationException error = Assert.Throws<TargetInvocationException>(() => method.Invoke(null, [state, current, previous]));
        Assert.Equal(ExceptionLiterals.InvalidNegativeMeterNumber, Assert.IsType<TariffCalcException>(error.InnerException).Message);
    }

    [Fact]
    public async Task MobileOffloadRejectsNegativeBeforeAnyDatabaseAccess()
    {
        Type type = typeof(IReadingListService).Assembly.GetTypes().Single(t => t.Name == "ReadingListService");
        IReadingListService service = (IReadingListService)RuntimeHelpers.GetUninitializedObject(type);
        ReadingException error = await Assert.ThrowsAsync<ReadingException>(() => service.OffloadAsync(
            [new MeterReadingListOffLoadInputDto { BillId = "1234567890001", CounterNumber = -1, CurrentCounterStateCode = 3 }],
            new AppUserManual(), CancellationToken.None));
        Assert.Contains(ExceptionLiterals.InvalidNegativeMeterNumber, error.Message);
        Assert.Contains("1234567890001", error.Message);
    }

    private static IMeterReadingCreateBaseHandler CreateImporter()
    {
        Type type = typeof(IMeterReadingCreateBaseHandler).Assembly.GetTypes().Single(t => t.Name == "MeterReadingCreateBaseHandler");
        // Negative data must be excluded before any configured tariff or database dependency is used.
        return (IMeterReadingCreateBaseHandler)RuntimeHelpers.GetUninitializedObject(type);
    }

    private static void AssertNegative(ValidationResult result, string property) =>
        Assert.Contains(result.Errors, error => error.PropertyName == property && error.ErrorMessage == ExceptionLiterals.InvalidNegativeMeterNumber);
}
