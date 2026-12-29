using Aban360.Common.Db.Services;
using Aban360.Common.Exceptions;
using Aban360.OldCalcPool.Application.Extentions;
using Aban360.OldCalcPool.Application.Features.WaterReturn.Handlers.Commands.Implementations;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

public sealed class UpdateLastReturnCauseTests
{
    [Fact]
    public void InputHasOnlyBillIdAndCauseCode()
    {
        Assert.Equal(new[] { "BillId", "ReturnCauseCode" },
            typeof(UpdateLastReturnCauseInput).GetProperties().Select(property => property.Name));
    }

    [Theory]
    [InlineData(null, 2)]
    [InlineData(" ", 2)]
    [InlineData("", 2)]
    [InlineData("123456789", 0)]
    [InlineData("123456789", -1)]
    public async Task RejectsInvalidInputBeforeDatabaseAccess(string? billId, int cause)
    {
        ServiceCollection services = new();
        services.AddSingleton<IConfiguration>(new ConfigurationBuilder().Build());
        services.AddSingleton<IHttpContextAccessor, HttpContextAccessor>();
        services.AddScoped<ICommonZoneService, CommonZoneService>();
        services.AddOldCalcPoolApplicationInjections();
        using ServiceProvider provider = services.BuildServiceProvider();
        IUpdateLastReturnCauseHandler handler = provider.GetRequiredService<IUpdateLastReturnCauseHandler>();
        UpdateLastReturnCauseInput input = new(billId!, cause);
        await Assert.ThrowsAsync<ReturnedBillException>(() => handler.Handle(input, null!, CancellationToken.None));
    }
}
