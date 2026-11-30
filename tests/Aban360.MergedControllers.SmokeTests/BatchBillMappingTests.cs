using System.Reflection;
using Aban360.CalculationPool.Application.Features.MeterReading.Services;
using Aban360.CalculationPool.Domain.Features.MeterReading.Dtos.Queries;
using Aban360.ClaimPool.Domain.Constants;
using Aban360.Common.BaseEntities;
using Aban360.OldCalcPool.Domain.Features.Db70.Dto.Queries;
using Aban360.OldCalcPool.Domain.Features.Processing.Dto.Commands;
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
        Type type = typeof(IMeterFlowService).Assembly.GetTypes().Single(candidate =>
            candidate is { IsClass: true, IsAbstract: false } && typeof(IMeterFlowService).IsAssignableFrom(candidate));
        ConstructorInfo constructor = type.GetConstructors().Single();
        object Resolve(ParameterInfo parameter)
        {
            Type contract = parameter.ParameterType;
            if (contract == typeof(IHttpContextAccessor)) return new HttpContextAccessor();
            if (contract == typeof(IConfiguration)) return new ConfigurationBuilder().Build();
            return BillingQueryStub.For(contract, method =>
            {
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

        object service = constructor.Invoke(constructor.GetParameters().Select(Resolve).ToArray());
        MeterReadingDetailDataOutputDto reading = new()
        {
            ZoneId = 131302, CustomerNumber = 42, BillId = "1234567890123", CurrentCounterStateCode = (short)state,
            PreviousDateJalali = "1405/01/01", CurrentDateJalali = "1405/02/01", ZaribFasl = 12_345,
            SumItems = 0, AbonFas = 0, FasBaha = 0, AbBaha = 0, Ztadil = 0, Consumption = 0,
            Shahrdari = 0, AbonAb = 0, MonthlyConsumption = 0, ZaribD = 0, DiscountSum = 0,
            Bodjeh = 0, ChkKarbari = 0, Avarez = 0,
        };
        BedBesCreateDto regional = await Call<BedBesCreateDto>("CalculationConfirmationGetBedBes", reading, string.Empty);
        ICollection<BillInsertDto> warehouse = await Call<ICollection<BillInsertDto>>(
            "CalculationConfirmationGetBillsInsertDto", new[] { regional }, Array.Empty<KasrHaDto>());

        Assert.Equal(expected, regional.ZaribFasl);
        Assert.Equal(expected, Assert.Single(warehouse).Item11);

        Task<T> Call<T>(string method, params object[] arguments) =>
            (Task<T>)type.GetMethod(method, BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(service, arguments)!;
    }
}
