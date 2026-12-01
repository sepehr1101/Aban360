using System.ComponentModel.DataAnnotations;
using System.Reflection;
using Aban360.Api.Controllers.V1.CalculationPool.Sale.Command;
using Aban360.CalculationPool.Application.Features.Sale.Services;
using Aban360.CalculationPool.Domain.Features.Sale.Dto.Input;
using Aban360.CalculationPool.Domain.Features.Sale.Dto.Output;
using Aban360.CalculationPool.Persistence.Features.Sale.Queries.Contracts;
using Aban360.Common.BaseEntities;
using Aban360.Common.Exceptions;
using Aban360.OldCalcPool.Domain.Features.Processing.Dto.Queries.Output;
using Aban360.OldCalcPool.Persistence.Features.Processing.Queries.Contracts;
using Microsoft.AspNetCore.Mvc;
using Xunit;

public sealed class TankerPrintTests
{
    [Theory]
    [InlineData(false, "1405/08/03", 81235, 500, "225")]
    [InlineData(false, "1405/09/03", 90456, 50, "0")]
    [InlineData(true, "1405/08/03", 99999, 0, "")]
    public async Task PrintPassesTheSelectedSaleKeyAndUsesOnlyItsInvoice(bool missing, string registerDate, int barge, long sumItems, string delivery)
    {
        TankerSaleKey key = new() { ZoneId = 131302, CustomerNumber = 42005, Barge = barge };
        ITankerQueryService tanker = (ITankerQueryService)BillingQueryStub.For(typeof(ITankerQueryService), (method, args) =>
        {
            Assert.Equal(nameof(ITankerQueryService.Get), method.Name);
            Assert.Same(key, Assert.Single(args));
            if (missing)
                throw new TankerException("Sale not found");
            return Task.FromResult(new TankerOutputDto { RegisterDateJalali = registerDate, CustomerNumber = key.CustomerNumber });
        });
        IBedBesQueryService bedBes = (IBedBesQueryService)BillingQueryStub.For(typeof(IBedBesQueryService), (method, args) =>
        {
            Assert.False(missing);
            Assert.Equal(nameof(IBedBesQueryService.GetTankerBill), method.Name);
            Assert.Collection(args, input => Assert.Same(key, input), date => Assert.Equal(registerDate, date));
            return Task.FromResult(new BedBesItemsOutputDto
            {
                BillId = barge.ToString(), SumItems = sumItems, Water = 200, Budget = 50, Tax = 25,
            });
        });
        Type contract = typeof(ITankerWaterQueriesService);
        Type implementation = contract.Assembly.GetTypes().Single(type => type.IsClass && contract.IsAssignableFrom(type));
        ITankerWaterQueriesService service = (ITankerWaterQueriesService)Activator.CreateInstance(implementation, tanker, bedBes)!;

        if (missing)
        {
            await Assert.ThrowsAsync<TankerException>(() => service.TankerWaterDetailByCustomerNumberGetAsync(key, CancellationToken.None));
            return;
        }

        ReportOutput<TankerHeaderOutputDto, StringDictionary> report =
            await service.TankerWaterDetailByCustomerNumberGetAsync(key, CancellationToken.None);
        Assert.Equal(barge.ToString(), report.ReportHeader.BillId);
        Assert.Equal(registerDate, report.ReportHeader.RegisterDateJalali);
        Assert.Equal(delivery, report.ReportData.Last().Title);
    }

    [Theory]
    [InlineData(nameof(TankerWaterController.GetSti), "sti")]
    [InlineData(nameof(TankerWaterController.Remove), "remove")]
    public void PostActionsRequireAPositiveBarge(string actionName, string route)
    {
        MethodInfo action = typeof(TankerWaterController).GetMethod(actionName)!;
        Assert.Equal(route, action.GetCustomAttribute<RouteAttribute>()!.Template);
        Assert.NotNull(action.GetCustomAttribute<HttpPostAttribute>());
        ParameterInfo input = action.GetParameters()[0];
        Assert.NotNull(input.GetCustomAttribute<FromBodyAttribute>());
        TankerSaleKey key = (TankerSaleKey)Activator.CreateInstance(input.ParameterType)!;
        key.ZoneId = 131302;
        key.CustomerNumber = 42005;
        Assert.False(Validator.TryValidateObject(key, new ValidationContext(key), [], validateAllProperties: true));
        key.Barge = 81235;
        Assert.True(Validator.TryValidateObject(key, new ValidationContext(key), [], validateAllProperties: true));
    }
}
