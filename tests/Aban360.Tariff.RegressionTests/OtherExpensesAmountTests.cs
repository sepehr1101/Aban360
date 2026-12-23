using System.Reflection;
using Aban360.CalculationPool.Application.Features.ServiceLink.Handler.Commands.Contracts;
using Aban360.CalculationPool.Domain.Constants;
using Aban360.CalculationPool.Domain.Features.ServiceLink;
using Aban360.ClaimPool.Domain.Features.Land.Dto.Queries;
using Aban360.ClaimPool.Domain.Features.Request.Dto.Commands;
using Aban360.ClaimPool.Persistence.Features.Request.Queries.Contracts;
using Aban360.Common.BaseEntities;
using Aban360.Common.Extensions;
using Aban360.Common.Literals;
using Aban360.OldCalcPool.Persistence.Features.Processing.Queries.Contracts;
using Microsoft.Extensions.Configuration;
using Xunit;

public sealed class OtherExpensesAmountTests
{
    [Theory]
    [InlineData(OtherExpensesEnum.ConnectDisconnect)]
    [InlineData(OtherExpensesEnum.MeterTest)]
    [InlineData(OtherExpensesEnum.Fines)]
    public async Task WarehouseReceivesEachItemAmountButPaymentIdUsesTheTotal(OtherExpensesEnum offering)
    {
        const long charge = 1000000;
        const long tax = 100000;
        const long total = charge + tax;
        const string billId = "5562853516313";
        MemberInfoGetDto member = new()
        {
            ZoneId = 131420, CustomerNumber = 123, BillId = billId, MainSiphon = "125",
            UsageId = 1, ZoneTitle = "zone", ReadingNumber = "001"
        };
        Type type = typeof(IOtherExpensesInsertHandler).Assembly.GetType(
            "Aban360.CalculationPool.Application.Features.ServiceLink.Handler.Commands.Implementations.OtherExpensesInsertHandler", true)!;
        ConstructorInfo constructor = type.GetConstructors().Single();
        object[] dependencies = constructor.GetParameters().Select(parameter =>
        {
            if (parameter.ParameterType == typeof(IConfiguration))
                return (object)new ConfigurationBuilder().Build();
            AfterSaleQueryProxy proxy = (AfterSaleQueryProxy)DispatchProxy.Create(parameter.ParameterType, typeof(AfterSaleQueryProxy));
            proxy.Call = (method, args) =>
            {
                if (parameter.ParameterType == typeof(IVariabService) && method.Name == "GetAndRenew")
                    return Task.FromResult(123m);
                if (parameter.ParameterType == typeof(IModifyTypeQueryService) && method.Name == "GetByKarten75")
                    return Task.FromResult(new ModifyTypeGetDto { Karten75Id = 1, RequestBillDetailsId = 2, Title = "debit" });
                if (parameter.ParameterType == typeof(IT100QueryService) && method.Name == "Get")
                    return Task.FromResult(new NumericDictionary((int)args[0]!, "item"));
                throw new InvalidOperationException($"Unexpected query {method.Name}");
            };
            return proxy;
        }).ToArray();
        IOtherExpensesInsertHandler handler = (IOtherExpensesInsertHandler)constructor.Invoke(dependencies);
        (IEnumerable<KartInsertDto> kartRows, IEnumerable<RequestBillDetailsInsertDto> warehouseRows) =
            await handler.GetKartAndRequestBillDetailDto(new(billId, offering, charge), member);

        Assert.Equal(2, kartRows.Count());
        Assert.Equal(2, warehouseRows.Count());
        foreach (KartInsertDto kart in kartRows)
        {
            long expected = kart.AmountItemId == 550 ? tax : charge;
            RequestBillDetailsInsertDto warehouse = warehouseRows.Single(row => row.ItemId == kart.AmountItemId);
            Assert.Equal(expected, kart.Sum);
            Assert.Equal(total, kart.TotalServicesAmount);
            Assert.Equal(expected, warehouse.Amount);
            Assert.Equal(expected, warehouse.FinalAmount);
            Assert.Equal(0L, warehouse.OffAmount);
            Assert.Equal(TransactionIdGenerator.GeneratePaymentId(total, billId, $"{CommonLiterals.BranchPayIdUniqueCode}00"), warehouse.PayId);
        }
        Assert.Equal(total, warehouseRows.Sum(row => row.FinalAmount));
    }
}
