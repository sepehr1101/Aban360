using Aban360.Common.ApplicationUser;
using Aban360.Common.BaseEntities;
using Aban360.OldCalcPool.Application.Features.WaterReturn.Handlers.Commands.Contracts;
using Aban360.OldCalcPool.Domain.Constants;
using Aban360.OldCalcPool.Domain.Features.Db70.Dto.Commands;
using Aban360.OldCalcPool.Domain.Features.WaterReturn.Dto.Queries;
using Xunit;

public sealed class PartialReturnConsumptionTests
{
    [Fact]
    public void ReturnCauseCrudAcceptsExplicitFlagAndPreservesLegacyUpdateBehavior()
    {
        Assert.True(System.Text.Json.JsonSerializer.Deserialize<BillReturnCauseCreateDto>("{}")!.IsPositiveConsumption);
        Assert.Null(System.Text.Json.JsonSerializer.Deserialize<BillReturnCauseUpdateDto>("{}")!.IsPositiveConsumption);
        Assert.False(System.Text.Json.JsonSerializer.Deserialize<BillReturnCauseUpdateDto>(
            """{"IsPositiveConsumption":false}""")!.IsPositiveConsumption);
    }

    [Theory]
    [InlineData(true, 0)]
    [InlineData(false, 20)]
    public async Task PartialReturnUsesConfiguredFlagAndKeepsRecalculatedConsumption(bool isPositiveConsumption, int returnedConsumption)
    {
        ComparisonFixture fixture = new(false, 2) { IsPositiveConsumptionOverride = isPositiveConsumption };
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
