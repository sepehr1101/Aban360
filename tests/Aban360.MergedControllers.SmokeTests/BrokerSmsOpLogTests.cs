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
using Xunit;

public sealed class BrokerSmsOpLogTests
{
    [Theory]
    [InlineData("success")]
    [InlineData("sms-failure")]
    [InlineData("invalid-status")]
    public async Task ResendLogsOnlyAcceptedSmsWithActualRecipientAndUser(string scenario)
    {
        const string recipient = "09135742556";
        TrackingOutputDto tracking = new()
        {
            TrackId = Guid.NewGuid(), TrackNumber = 8123, ZoneId = 131420,
            BillId = "5562853516313",
            StatusId = scenario == "invalid-status" ? 0 : (int)RequestStatusEnum.RefferedToEquipment,
        };
        MoshtrakOutputDto request = new()
        {
            ZoneTitle = "test-zone", FullName = "test-customer", MeterDiameterId = 1,
            CounterType = 1, KitId = 5, NotificationMobile = "09000000000",
        };
        IAppUser user = new AppUserManual();
        List<string> calls = [];
        EquipmentBrokerZone broker = new()
        {
            EquipmentBroker = new EquipmentBroker { ApiUrl = "https://example.test/your-packId/your-trackNumber/your-kit-code" },
        };

        Type type = typeof(IRequestDisplayService).Assembly.GetType("Aban360.ClaimPool.Application.Features.Request.Services.RequestDisplayService")!;
        ConstructorInfo constructor = Assert.Single(type.GetConstructors());
        object[] dependencies = constructor.GetParameters().Select(parameter => BillingQueryStub.For(parameter.ParameterType, (method, arguments) =>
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
                Assert.Equal($"ارسال مجدد پیامک ارجاع به کارگزار بابت شماره پیگیری {tracking.TrackNumber} و شناسه قبض {tracking.BillId} به شماره همراه {recipient} انجام شد.", arguments[0]);
                Assert.Same(user, arguments[1]);
                calls.Add("log");
                return Task.CompletedTask;
            }
            throw new InvalidOperationException($"Unexpected dependency call: {parameter.ParameterType.Name}.{method.Name}");
        })).ToArray();
        IRequestDisplayService service = (IRequestDisplayService)constructor.Invoke(dependencies);

        if (scenario == "invalid-status")
        {
            await Assert.ThrowsAsync<InvalidTrackingException>(() => service.SendBrokerSms(tracking.TrackId, user, CancellationToken.None));
            Assert.Empty(calls);
        }
        else if (scenario == "sms-failure")
        {
            await Assert.ThrowsAsync<HttpRequestException>(() => service.SendBrokerSms(tracking.TrackId, user, CancellationToken.None));
            Assert.Equal(new[] { "sms" }, calls);
        }
        else
        {
            await service.SendBrokerSms(tracking.TrackId, user, CancellationToken.None);
            Assert.Equal(new[] { "sms", "log" }, calls);
        }
    }
}
