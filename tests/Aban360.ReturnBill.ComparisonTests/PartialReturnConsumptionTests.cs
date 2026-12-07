using Aban360.Common.ApplicationUser;
using Aban360.Common.BaseEntities;
using Aban360.OldCalcPool.Application.Features.WaterReturn.Handlers.Commands.Contracts;
using Aban360.OldCalcPool.Domain.Constants;
using Aban360.OldCalcPool.Domain.Features.Db70.Dto.Commands;
using Aban360.OldCalcPool.Domain.Features.Db70.Dto.Queries;
using Aban360.OldCalcPool.Domain.Features.WaterReturn.Dto.Queries;
using Xunit;

public sealed class PartialReturnConsumptionTests
{
    [Fact]
    public void ReturnCauseCrudAcceptsExplicitFlagAndPreservesLegacyUpdateBehavior()
    {
        System.Text.Json.JsonSerializerOptions webJson = new(System.Text.Json.JsonSerializerDefaults.Web);
        Assert.True(System.Text.Json.JsonSerializer.Deserialize<BillReturnCauseCreateDto>("{}", webJson)!.HasConsumption);
        Assert.Null(System.Text.Json.JsonSerializer.Deserialize<BillReturnCauseUpdateDto>("{}", webJson)!.HasConsumption);
        Assert.False(System.Text.Json.JsonSerializer.Deserialize<BillReturnCauseUpdateDto>(
            """{"hasConsumption":false}""", webJson)!.HasConsumption);
        System.Text.Json.JsonElement response = System.Text.Json.JsonSerializer.SerializeToElement(
            new BillReturnCauseGetDto { HasConsumption = false }, webJson);
        Assert.False(response.GetProperty("hasConsumption").GetBoolean());
        Assert.False(response.TryGetProperty("isPositiveConsumption", out _));
    }

    [Theory]
    [InlineData(true, 20)]
    [InlineData(false, 0)]
    public async Task PartialReturnUsesConfiguredFlagAndKeepsRecalculatedConsumption(bool hasConsumption, int returnedConsumption)
    {
        ComparisonFixture fixture = new(false, 2) { HasConsumptionOverride = hasConsumption };
        fixture.Bills[0].Masraf = 10;
        fixture.Bills[1].Masraf = 10;
        fixture.Bills[2].Masraf = 10;
        fixture.Tariff.Consumption = 50;

        IReturnBillPartialHandler handler = (IReturnBillPartialHandler)fixture.Create("ReturnBillPartialHandler");
        FlatReportOutput<ReturnBillHeaderOutputDto, ReturnBillOutputDto> report = await handler.Handle(
            new ReturnBillPartialInputDto
            {
                BillId = fixture.Customer.BillId,
                FromDateJalali = "1404/01/01",
                ToDateJalali = "1404/04/01",
                ReturnCauseId = (int)ReturnCauseEnum.KharabiKontor,
                CalculationType = ReturnedBillCalculationTypeEnum.UserInput,
                UserInput = 10.25f
            }, new AppUserManual(), CancellationToken.None);

        Assert.Equal(30m, report.ReportData.PreviousValues.Consumption);
        Assert.Equal(50m, report.ReportData.CurrentValues.Consumption);
        Assert.Equal((decimal)returnedConsumption, report.ReportData.ReturnValues.Consumption);
    }
}
