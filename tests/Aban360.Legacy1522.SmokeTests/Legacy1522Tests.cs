using Aban360.Api.Controllers.V1.ClaimPool.Request.Commands;
using Aban360.ClaimPool.Application.Features.Request.Services;
using Aban360.ClaimPool.Domain.Features.Request.Dto.Commands;
using Aban360.Common.Extensions;
using Aban360.Common.Literals;
using Aban360.NotificationPool.Application.Features.Sms;
using Aban360.NotificationPool.Domain.Features.Sms;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

public sealed class Legacy1522Tests
{
    [Theory]
    [InlineData(1, "1,43")]
    [InlineData(2, "1,2,43,44")]
    [InlineData(3, "40")]
    [InlineData(4, "41")]
    [InlineData(5, "39")]
    public void Sale(int key, string expected) => Assert.Equal(expected, string.Join(",", Legacy1522Policy.SaleServices(key)!));

    [Theory]
    [InlineData(1, "3,46")]
    [InlineData(2, "5")]
    [InlineData(3, "7")]
    [InlineData(4, "6")]
    [InlineData(5, "47")]
    [InlineData(6, "74")]
    public void AfterSale(int key, string expected) => Assert.Equal(expected, string.Join(",", Legacy1522Policy.AfterSaleServices(key)!));

    [Theory]
    [InlineData(1, 63)] [InlineData(2, 66)] [InlineData(3, 60)] [InlineData(4, 62)]
    [InlineData(5, 75)] [InlineData(6, 76)] [InlineData(7, 72)] [InlineData(8, 78)]
    public void Water(int key, int code) => Assert.Equal(code, Legacy1522Policy.WaterService(key));

    [Fact]
    public void InvalidMenusAndDuplicateRules()
    {
        Assert.Null(Legacy1522Policy.SaleServices(6));
        Assert.Null(Legacy1522Policy.AfterSaleServices(7));
        Assert.Null(Legacy1522Policy.WaterService(9));
        Assert.True(Legacy1522Policy.IsSaleDuplicate(false, 1, "123456 ", "123456", 123));
        Assert.False(Legacy1522Policy.IsSaleDuplicate(true, 1, "123456", "123456", 123));
        Assert.False(Legacy1522Policy.IsSaleDuplicate(false, 4, "123456", "123456", 123));
        Assert.False(Legacy1522Policy.IsSaleDuplicate(false, 1, "123456", "234567", 123));
        Assert.False(Legacy1522Policy.IsSaleDuplicate(false, 1, "123456", "123456", null));
        Assert.False(Legacy1522Policy.IsWaterDuplicate(2));
        Assert.True(Legacy1522Policy.IsWaterDuplicate(3));
    }

    [Theory]
    [InlineData(null, false)] [InlineData("", false)] [InlineData("00/00/00", false)]
    [InlineData("1400/01/01", true)]
    public void ExistingSewage(string? date, bool expected) => Assert.Equal(expected, Legacy1522Policy.HasSewage(date));

    [Fact]
    public void LegacyPreparation()
    {
        MoshtrakCreateDto sale = new() { s0 = 1, s1 = 1, s26 = 1, s27 = 1 };
        Legacy1522Policy.ApplySalePreparation(sale, true);
        Assert.Equal((0, 0, 1, 1, 1, 1, 1), (sale.s26, sale.s27, sale.s11, sale.s12, sale.s21, sale.s22, sale.s23));
        MoshtrakCreateDto afterSale = new() { s16 = 1 };
        Legacy1522Policy.ApplyAfterSalePreparation(afterSale, true);
        Assert.Equal((1, 1), (afterSale.s26, afterSale.s27));
    }

    [Fact]
    public void LegacyCheckDigit() => Assert.Equal("12345674", TransactionIdGenerator.AppendCheckDigit("1234567"));

    [Theory]
    [InlineData(2, "فروش انشعاب جدید", "شناسه قبض همسایه: 111111")]
    [InlineData(3, "خدمات پس از فروش", "شناسه قبض: 222222")]
    [InlineData(4, "خدمات آب بها", "شناسه قبض: 222222")]
    public void OperationLogIdentifiesSourceAndRequest(int key, string service, string bill)
    {
        string text = Legacy1522Policy.RegistrationLog(key, new() { NeighbourBillId = "111111", BillId = "222222", ServiceId = 4 }, 123456);
        Assert.Contains(service, text);
        Assert.Contains(bill, text);
        Assert.Contains($"کلید {key}", text);
        Assert.Contains("کد خدمت کلید: 4", text);
        Assert.Contains("شماره پیگیری: 123456", text);
    }

    [Fact]
    public async Task DisabledAndUnauthorizedDoNotRegister()
    {
        RegistrationStub registration = new();
        Legacy1522RequestController controller = Controller(registration, new SmsStub(), enabled: false);
        ObjectResult unauthorized = Assert.IsType<ObjectResult>(await controller.SetKey2(new(), default));
        Assert.Equal(401, unauthorized.StatusCode);
        controller.Request.Headers[LegacyApiKey.HeaderName] = LegacyApiKey.Value;
        ObjectResult disabled = Assert.IsType<ObjectResult>(await controller.SetKey3(new(), default));
        Assert.Equal(503, disabled.StatusCode);
        Assert.Equal(0, registration.Calls);
    }

    [Fact]
    public async Task RegistrationSmsFailureDoesNotTurnCommittedRequestIntoError()
    {
        RegistrationStub registration = new() { Response = new(200, "sent", [], 98765, new("09120000000", "message", Guid.NewGuid())) };
        Legacy1522RequestController controller = Controller(registration, new SmsStub { Fail = true }, true);
        controller.Request.Headers[LegacyApiKey.HeaderName] = LegacyApiKey.Value;
        ObjectResult response = Assert.IsType<ObjectResult>(await controller.SetKey4(new(), default));
        Assert.Equal(200, response.StatusCode);
        Legacy1522Response body = Assert.IsType<Legacy1522Response>(response.Value);
        Assert.Equal(200, body.ErrorCode);
        Assert.Contains("98765", body.Message);
        Assert.Equal(4, registration.LastKey);
    }

    [Fact]
    public async Task ConflictContractIsNotWrapped()
    {
        RegistrationStub registration = new() { Response = new(409, "54321", []) };
        Legacy1522RequestController controller = Controller(registration, new SmsStub(), true);
        controller.Request.Headers[LegacyApiKey.HeaderName] = LegacyApiKey.Value;
        ObjectResult response = Assert.IsType<ObjectResult>(await controller.SetKey3(new(), default));
        Assert.Equal(409, response.StatusCode);
        Assert.Equal(new Legacy1522Response("54321", 409), response.Value);
    }

    private static Legacy1522RequestController Controller(RegistrationStub registration, SmsStub sms, bool enabled)
    {
        IConfiguration configuration = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
            { ["Legacy1522:Enabled"] = enabled.ToString() }).Build();
        return new(registration, sms, configuration, NullLogger<Legacy1522RequestController>.Instance)
        { ControllerContext = new() { HttpContext = new DefaultHttpContext() } };
    }

    private sealed class RegistrationStub : ILegacy1522RegistrationService
    {
        public int Calls { get; private set; }
        public int LastKey { get; private set; }
        public Legacy1522Result Response { get; init; } = new(200, "ok", []);
        public Task<Legacy1522Result> RegisterLegacy1522Async(int key, Legacy1522Input input, CancellationToken cancellationToken)
        { Calls++; LastKey = key; return Task.FromResult(Response); }
    }

    private sealed class SmsStub : ISmsOldHandler
    {
        public bool Fail { get; init; }
        public Task SendNew(string mobile, string text, Guid trackingId) => Fail ? Task.FromException(new InvalidOperationException()) : Task.CompletedTask;
        public Task Send(string mobile, string text, Guid trackingId = default, SmsMessageType messageType = SmsMessageType.Notification) => SendNew(mobile, text, trackingId);
        public Task Send(string mobile, string text, Guid trackingId) => SendNew(mobile, text, trackingId);
        public Task Send(IEnumerable<SendSmsDataDto> data, SmsMessageType messageType = SmsMessageType.Notification) => Task.CompletedTask;
    }
}
