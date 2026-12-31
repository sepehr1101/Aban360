using Aban360.ClaimPool.Persistence.Features.Request;
using System.Reflection;
using Aban360.ClaimPool.Application.Features.Request.Services;
using Aban360.ClaimPool.Domain.Constants;
using Aban360.ClaimPool.Domain.Features.Request.Dto.Queries;
using Aban360.ClaimPool.Persistence.Features.Request.Queries.Contracts;
using Aban360.Common.ApplicationUser;
using Aban360.Common.Db.Services;
using Aban360.Common.Exceptions;
using Aban360.InstallationPool.Domain.Features.Definition.Entities;
using Aban360.InstallationPool.Persistence.Features.Queries.Contracts;
using Aban360.NotificationPool.Application.Features.Sms;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

public sealed class BrokerSmsOpLogTests
{
    [Fact]
    public async Task BatchChecksEligibilityAndKeepsGatewayAndAuditFailuresSeparate()
    {
        const string date = "1403/12/30";
        AppUserManual user = new() { IsAdmin = true };
        List<int> sends = [];
        List<string> outcomes = [];
        int current = 0;
        Type type = typeof(IRequestDisplayService).Assembly.GetType("Aban360.ClaimPool.Application.Features.Request.Services.RequestDisplayService")!;
        ConstructorInfo constructor = Assert.Single(type.GetConstructors());
        object[] dependencies = constructor.GetParameters().Select(parameter => typeof(ILogger).IsAssignableFrom(parameter.ParameterType)
            ? Activator.CreateInstance(typeof(NullLogger<>).MakeGenericType(type))!
            : BillingQueryStub.For(parameter.ParameterType, (method, arguments) =>
        {
            if (parameter.ParameterType == typeof(ICommonZoneService))
                return Task.FromResult<IEnumerable<int>>([42]);
            if (parameter.ParameterType == typeof(IBrokerSmsBatchStore))
            {
                if (method.Name == "Find")
                {
                    Assert.Equal(date, arguments[0]);
                    Assert.Equal(95, arguments[1]);
                    Assert.Equal(new[] { 42 }, (int[])arguments[2]!);
                    return Task.FromResult<IEnumerable<int>>([1, 1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11, 12, 13, 14, 15, 16, 17, 18]);
                }
                if (method.Name == "Reserve")
                {
                    if (current == 10)
                        return Task.FromException<bool>(new InvalidOperationException("storage failed"));
                    return Task.FromResult(current != 4);
                }
                outcomes.Add((string)arguments[1]!);
                return current is 14 or 15 ? Task.FromException(new InvalidOperationException("audit failed")) : Task.CompletedTask;
            }
            if (parameter.ParameterType == typeof(ITrackingQueryService))
            {
                current = (int)arguments[0]!;
                if (current == 11)
                    return Task.FromException<TrackingOutputDto>(new InvalidTrackNumberException("پیگیری یافت نشد"));
                return Task.FromResult(new TrackingOutputDto
                {
                    TrackId = Guid.NewGuid(), TrackNumber = current, StatusId = current == 2 ? 90 : 95,
                    ZoneId = current == 3 ? 43 : 42, InsertDateJalali = current == 8 ? "1403/12/29" : date
                });
            }
            if (parameter.ParameterType == typeof(IMoshtrakQueryService))
            {
                if (current == 12)
                    return Task.FromException<IEnumerable<MoshtrakOutputDto>>(new InvalidTrackingException("اطلاعات درخواست یافت نشد"));
                MoshtrakOutputDto request = new()
                {
                    BrokerId = current == 7 ? 0 : 1, KitId = current == 16 ? 0 : 2, MeterDiameterId = 1, CounterType = 1,
                    NotificationMobile = current == 9 ? "" : "09120000000"
                };
                return Task.FromResult<IEnumerable<MoshtrakOutputDto>>(current == 17 ? [request, request] : [request]);
            }
            if (parameter.ParameterType == typeof(IEquipmentBrokerZoneQueryService))
                return Task.FromResult<EquipmentBrokerZone?>(new() { EquipmentBroker = new() { ApiUrl = current == 13 ? "" : "https://example.test/your-trackNumber" } });
            if (parameter.ParameterType == typeof(ISmsOldHandler))
            {
                Assert.Equal("09135742556", arguments[0]);
                sends.Add(current);
                return current switch
                {
                    1 or 15 => Task.FromException(new HttpRequestException()),
                    18 => Task.FromException(new HttpRequestException("secret gateway response", null, System.Net.HttpStatusCode.BadRequest)),
                    _ => Task.CompletedTask
                };
            }
            if (parameter.ParameterType == typeof(IOpLogCommandService))
                return current == 5 ? Task.FromException(new InvalidOperationException()) : Task.CompletedTask;
            throw new InvalidOperationException(method.Name);
        })).ToArray();
        IRequestDisplayService service = (IRequestDisplayService)constructor.Invoke(dependencies);
        await Assert.ThrowsAsync<AccessZoneException>(() => service.SendBrokerSmsByDate(date, new AppUserManual { IsAdmin = false }, default));
        foreach (string invalid in new[] { "", "1402/12/30", "1403/7/01", "1500/01/01" })
            await Assert.ThrowsAsync<InvalidTrackingException>(() => service.SendBrokerSmsByDate(invalid, user, default));
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => service.SendBrokerSmsByDate(date, user, new CancellationToken(true)));
        BrokerSmsBatchResult result = await service.SendBrokerSmsByDate(date, user, default);
        Assert.Equal(18, result.Total);
        Assert.Equal(4, result.Accepted);
        Assert.Equal(new[] { 1, 5, 6, 9, 14, 15, 18 }, sends);
        Assert.Equal(new[] { "SendUnknown", "AcceptedLogFailed", "Accepted", "Accepted", "Accepted", "SendUnknown", "SendUnknown" }, outcomes);
        Assert.Equal(new[] { "SendUnknown", "NoLongerEligible", "NoLongerEligible", "AlreadyReservedOrInactive",
            "AcceptedLogFailed", "Accepted", "InvalidBrokerData", "NoLongerEligible", "Accepted", "PreparationFailed",
            "PreparationFailed", "PreparationFailed", "PreparationFailed", "AcceptedAuditFailed", "SendUnknown",
            "InvalidBrokerData", "PreparationFailed", "SendUnknown" }, result.Items.Select(x => x.Outcome));
        Dictionary<int, BrokerSmsItem> items = result.Items.ToDictionary(item => item.TrackNumber);
        Assert.All(items.Values.Where(item => item.Outcome != "Accepted"), item => Assert.False(string.IsNullOrWhiteSpace(item.ErrorMessage)));
        Assert.Null(items[6].ErrorMessage);
        Assert.Null(items[9].ErrorMessage);
        Assert.Contains("90", items[2].ErrorMessage);
        Assert.Contains("1403/12/29", items[8].ErrorMessage);
        Assert.Contains("OpLog", items[5].ErrorMessage);
        Assert.Contains("BrokerId=0", items[7].ErrorMessage);
        Assert.Contains("رزرو ارسال در dbo.BrokerSmsResend", items[10].ErrorMessage);
        Assert.Contains("پیگیری یافت نشد", items[11].ErrorMessage);
        Assert.Contains("moshtrak", items[12].ErrorMessage);
        Assert.Contains("اطلاعات درخواست یافت نشد", items[12].ErrorMessage);
        Assert.Contains("آدرس خرید تجهیزات", items[13].ErrorMessage);
        Assert.Contains("ثبت نتیجه ارسال", items[14].ErrorMessage);
        Assert.Contains("ارسال پیامک به سرویس پیامک", items[15].ErrorMessage);
        Assert.Contains("ثبت نتیجه ارسال", items[15].ErrorMessage);
        Assert.Contains("KitId=0", items[16].ErrorMessage);
        Assert.Contains("2 رکورد", items[17].ErrorMessage);
        Assert.Contains("HTTP 400", items[18].ErrorMessage);
        Assert.DoesNotContain("secret gateway response", items[18].ErrorMessage);
    }

    [Theory]
    [InlineData("success")]
    [InlineData("sms-failure")]
    [InlineData("persian-digits")]
    [InlineData("missing")]
    [InlineData("invalid-mobile")]
    [InlineData("invalid-status")]
    public async Task ResendLogsOnlyAcceptedSmsWithActualRecipientAndUser(string scenario)
    {
        const string recipient = "09000000000";
        const string masked = "090******00";
        string? mobileNumber = scenario switch
        {
            "persian-digits" => "۹۰۰۰۰۰۰۰۰۰",
            "missing" => null,
            "invalid-mobile" => "bad",
            _ => recipient,
        };
        TrackingOutputDto tracking = new()
        {
            TrackId = Guid.NewGuid(), TrackNumber = 8123, ZoneId = 131420,
            BillId = "5562853516313",
            StatusId = scenario == "invalid-status" ? 0 : (int)RequestStatusEnum.RefferedToEquipment,
        };
        MoshtrakOutputDto request = new()
        {
            ZoneTitle = "test-zone", FullName = "test-customer", MeterDiameterId = 1,
            CounterType = 1, BrokerId = 1, KitId = 5, NotificationMobile = "09120000000",
            MobileNumber = "09350000000",
        };
        IAppUser user = new AppUserManual();
        List<string> calls = [];
        EquipmentBrokerZone broker = new()
        {
            EquipmentBroker = new EquipmentBroker { ApiUrl = "https://example.test/your-packId/your-trackNumber/your-kit-code" },
        };

        Type type = typeof(IRequestDisplayService).Assembly.GetType("Aban360.ClaimPool.Application.Features.Request.Services.RequestDisplayService")!;
        ConstructorInfo constructor = Assert.Single(type.GetConstructors());
        object[] dependencies = constructor.GetParameters().Select(parameter => typeof(ILogger).IsAssignableFrom(parameter.ParameterType)
            ? Activator.CreateInstance(typeof(NullLogger<>).MakeGenericType(type))!
            : BillingQueryStub.For(parameter.ParameterType, (method, arguments) =>
        {
            if (parameter.ParameterType == typeof(ITrackingQueryService))
                return Task.FromResult(tracking);
            if (parameter.ParameterType == typeof(IMoshtrakQueryService))
                return Task.FromResult<IEnumerable<MoshtrakOutputDto>>([request]);
            if (parameter.ParameterType == typeof(ICommonZoneService))
                return Task.FromResult<IEnumerable<int>>([tracking.ZoneId]);
            if (parameter.ParameterType == typeof(IEquipmentBrokerZoneQueryService))
                return Task.FromResult<EquipmentBrokerZone?>(broker);
            if (parameter.ParameterType == typeof(ISmsOldHandler))
            {
                Assert.Equal(nameof(ISmsOldHandler.Send), method.Name);
                Assert.Equal(recipient, arguments[0]);
                Assert.Equal(tracking.TrackId, arguments[2]);
                calls.Add("sms");
                return scenario == "sms-failure" ? Task.FromException(new HttpRequestException("SMS failed")) : Task.CompletedTask;
            }
            if (parameter.ParameterType == typeof(IOpLogCommandService))
            {
                Assert.Equal(nameof(IOpLogCommandService.Insert), method.Name);
                Assert.Equal($"ارسال مجدد پیامک ارجاع به کارگزار بابت شماره پیگیری {tracking.TrackNumber} و شناسه قبض {tracking.BillId} به شماره همراه {masked} انجام شد.", arguments[0]);
                Assert.Same(user, arguments[1]);
                calls.Add("log");
                return Task.CompletedTask;
            }
            throw new InvalidOperationException($"Unexpected dependency call: {parameter.ParameterType.Name}.{method.Name}");
        })).ToArray();
        IRequestDisplayService service = (IRequestDisplayService)constructor.Invoke(dependencies);

        if (scenario is "invalid-status" or "missing" or "invalid-mobile")
        {
            await Assert.ThrowsAsync<InvalidTrackingException>(() => service.SendBrokerSms(tracking.TrackId, mobileNumber, user, CancellationToken.None));
            Assert.Empty(calls);
        }
        else if (scenario == "sms-failure")
        {
            await Assert.ThrowsAsync<HttpRequestException>(() => service.SendBrokerSms(tracking.TrackId, mobileNumber, user, CancellationToken.None));
            Assert.Equal(new[] { "sms" }, calls);
        }
        else
        {
            await service.SendBrokerSms(tracking.TrackId, mobileNumber, user, CancellationToken.None);
            Assert.Equal(new[] { "sms", "log" }, calls);
        }
    }
}
