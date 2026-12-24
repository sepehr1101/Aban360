using Aban360.Api.Controllers.V1.ClaimPool.Land.Queries;
using Aban360.Common.BaseEntities;
using Aban360.Common.Db.Extensions;
using Aban360.Common.Db.Services;
using Aban360.Common.Literals;
using Aban360.ReportPool.Domain.Base;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

public sealed class LegacyMemberValidationTests
{
    [Theory]
    [InlineData("12309124", true, 200)]
    [InlineData("00012309124", true, 200)]
    [InlineData("12309124", false, 404)]
    [InlineData("abc09124", false, 404)]
    public async Task LooksUpBillIdWithoutParsing(string billId, bool exists, int status)
    {
        Lookup lookup = new(exists ? new ZoneIdAndCustomerNumber(101, 123) : null);
        ObjectResult result = Assert.IsAssignableFrom<ObjectResult>(await Create(lookup, LegacyApiKey.Value).IsValid(billId, default));
        Assert.Equal(status, result.StatusCode);
        Assert.Equal(status, Assert.IsType<LegacyMemberValidationResponse>(result.Value).ErrorCode);
        Assert.Equal(billId, lookup.LastBillId);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public async Task BlankInputDoesNotQuery(string? billId)
    {
        Lookup lookup = new(null);
        ObjectResult result = Assert.IsAssignableFrom<ObjectResult>(await Create(lookup, LegacyApiKey.Value).IsValid(billId, default));
        Assert.Equal(404, result.StatusCode);
        Assert.Null(lookup.LastBillId);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("wrong")]
    public async Task UnauthorizedDoesNotQuery(string? key)
    {
        Lookup lookup = new(null);
        ObjectResult result = Assert.IsAssignableFrom<ObjectResult>(await Create(lookup, key).IsValid("12309124", default));
        Assert.Equal(401, result.StatusCode);
        Assert.Null(lookup.LastBillId);
    }

    [Fact]
    public async Task RepeatedApiKeyHeaderIsRejected()
    {
        Lookup lookup = new(null);
        LegacyMemberValidationController controller = Create(lookup, null);
        controller.Request.Headers[LegacyApiKey.HeaderName] = new Microsoft.Extensions.Primitives.StringValues([LegacyApiKey.Value, LegacyApiKey.Value]);
        ObjectResult result = Assert.IsAssignableFrom<ObjectResult>(await controller.IsValid("12309124", default));
        Assert.Equal(401, result.StatusCode);
        Assert.Null(lookup.LastBillId);
    }

    [Fact]
    public async Task LookupFailurePreservesLegacyNotFoundResponse()
    {
        Lookup lookup = new(null) { Fail = true };
        Assert.IsType<NotFoundObjectResult>(await Create(lookup, LegacyApiKey.Value).IsValid("12309124", default));
    }

    [Fact]
    public void SharedKeyAndDependencyRegistration()
    {
        Assert.Equal(LegacyApiKey.HeaderName, ReportLiterals.XApiKey);
        Assert.Equal(LegacyApiKey.Value, ReportLiterals.NowGenerateBillXApiKey);
        ServiceCollection services = new();
        services.AddSingleton<IConfiguration>(new ConfigurationBuilder().Build());
        services.AddCommonDbInjections();
        using ServiceProvider provider = services.BuildServiceProvider();
        using IServiceScope scope = provider.CreateScope();
        Assert.IsType<CommonMemberQueryService>(scope.ServiceProvider.GetRequiredService<ICommonMemberQueryService>());
    }

    private static LegacyMemberValidationController Create(Lookup lookup, string? key)
    {
        ICommonMemberQueryService members = (ICommonMemberQueryService)Stub.For(typeof(ICommonMemberQueryService), (method, args) =>
        {
            Assert.Equal(nameof(ICommonMemberQueryService.Get), method.Name);
            lookup.LastBillId = Assert.IsType<string>(args[0]);
            Assert.False(Assert.IsType<bool>(args[1]));
            if (lookup.Fail)
                throw new InvalidOperationException("Test lookup failure");
            return Task.FromResult(lookup.Member);
        });
        LegacyMemberValidationController controller = new(members, NullLogger<LegacyMemberValidationController>.Instance)
        {
            ControllerContext = new ControllerContext { HttpContext = new DefaultHttpContext() }
        };
        if (key is not null)
            controller.Request.Headers[LegacyApiKey.HeaderName] = key;
        return controller;
    }

    private sealed class Lookup(ZoneIdAndCustomerNumber? member)
    {
        public ZoneIdAndCustomerNumber? Member => member;
        public string? LastBillId { get; set; }
        public bool Fail { get; set; }
    }
}
