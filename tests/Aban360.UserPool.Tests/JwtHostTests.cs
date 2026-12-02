using System.IdentityModel.Tokens.Jwt;
using System.Net;
using System.Net.Http.Headers;
using System.Reflection;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using Aban360.UserPool.Domain.Constants;
using Aban360.UserPool.Domain.Features.Auth.Entities;
using Aban360.UserPool.Persistence.Features.Auth.Queries.Contracts;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ApplicationParts;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.IdentityModel.Tokens;
using Xunit;

namespace Aban360.UserPool.Tests;

public sealed class JwtHostTests
{
    [Theory]
    [InlineData(false, "valid", HttpStatusCode.OK)]
    [InlineData(true, "valid", HttpStatusCode.OK)]
    [InlineData(false, "expired", HttpStatusCode.Unauthorized)]
    [InlineData(true, "expired", HttpStatusCode.Unauthorized)]
    [InlineData(false, "wrong-key", HttpStatusCode.Unauthorized)]
    [InlineData(true, "wrong-key", HttpStatusCode.Unauthorized)]
    [InlineData(false, "old-serial", HttpStatusCode.Unauthorized)]
    [InlineData(true, "old-serial", HttpStatusCode.Unauthorized)]
    [InlineData(false, "inactive-user", HttpStatusCode.Unauthorized)]
    [InlineData(true, "inactive-user", HttpStatusCode.Unauthorized)]
    [InlineData(false, "missing-user", HttpStatusCode.Unauthorized)]
    [InlineData(true, "missing-user", HttpStatusCode.Unauthorized)]
    [InlineData(false, "no-token", HttpStatusCode.Unauthorized)]
    [InlineData(true, "no-token", HttpStatusCode.Unauthorized)]
    [InlineData(false, "admin-policy", HttpStatusCode.OK)]
    [InlineData(true, "admin-policy", HttpStatusCode.OK)]
    [InlineData(false, "user-on-admin-route", HttpStatusCode.Forbidden)]
    [InlineData(true, "user-on-admin-route", HttpStatusCode.Forbidden)]
    public async Task HostValidatesSignedJwtAndCurrentUser(bool bridge, string scenario, HttpStatusCode expected)
    {
        Guid userId = Guid.NewGuid();
        const string currentSerial = "current-serial";
        string key = Convert.ToHexString(RandomNumberGenerator.GetBytes(32));
        User user = new()
        {
            Id = userId,
            SerialNumber = currentSerial,
            ValidTo = scenario == "inactive-user" ? DateTime.UtcNow.AddDays(-1) : null,
        };
        int userReads = 0;
        List<TokenFailureTypeEnum> failures = [];

        WebApplicationBuilder builder = WebApplication.CreateEmptyBuilder(new WebApplicationOptions
        {
            EnvironmentName = "Testing",
            ApplicationName = typeof(UserPoolProbeController).Assembly.FullName,
        });
        builder.WebHost.UseTestServer();
        builder.Configuration.AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["BearerTokens:Key"] = key,
            ["BearerTokens:Issuer"] = "Aban360.UserPool.Tests",
            ["BearerTokens:Audience"] = "Aban360.UserPool.Tests",
            ["ConnectionStrings:DefaultConnection"] = HostRegistration.IsolatedConnection,
            ["ConnectionStrings:ReportConnection"] = HostRegistration.IsolatedConnection,
        });
        builder.Services.AddHttpContextAccessor();
        HostRegistration.AddDependencies(builder.Services, builder.Configuration, bridge);
        builder.Services.Replace(ServiceDescriptor.Scoped<IUserQueryService>(_ =>
            QueryStub.Create<IUserQueryService>((method, args) =>
            {
                Assert.Equal(nameof(IUserQueryService.Get), method.Name);
                Assert.Equal(userId, Assert.IsType<Guid>(Assert.Single(args)));
                userReads++;
                return Task.FromResult(scenario == "missing-user" ? null : user);
            })));
        builder.Services.Replace(ServiceDescriptor.Scoped<ITokenFailureTypeQueryService>(_ =>
            QueryStub.Create<ITokenFailureTypeQueryService>((_, args) =>
            {
                TokenFailureTypeEnum failure = Assert.IsType<TokenFailureTypeEnum>(Assert.Single(args));
                failures.Add(failure);
                return Task.FromResult(new TokenFailureType { Title = "Rejected test token" });
            })));

        if (bridge)
            Aban360.BrdigeApi.Extensions.ConfigureAuth.AddAuth(builder.Services, builder.Configuration);
        else
            Aban360.Api.Extensions.ConfigureAuth.AddAuth(builder.Services, builder.Configuration);

        builder.Services.AddControllers().ConfigureApplicationPartManager(parts =>
        {
            parts.ApplicationParts.Clear();
            parts.ApplicationParts.Add(new AssemblyPart(typeof(UserPoolProbeController).Assembly));
        });
        await using WebApplication app = builder.Build();
        app.UseRouting();
        app.UseAuthentication();
        app.UseAuthorization();
        app.MapControllers();
        await app.StartAsync();

        using HttpClient client = app.GetTestClient();
        string path = scenario is "admin-policy" or "user-on-admin-route" ? "/test/userpool/admin" : "/test/userpool/user";
        using HttpRequestMessage request = new(HttpMethod.Get, path);
        if (scenario != "no-token")
        {
            List<Claim> claims =
            [
                new(ClaimTypes.UserData, userId.ToString()),
                new(ClaimTypes.SerialNumber, scenario == "old-serial" ? "obsolete-serial" : currentSerial),
            ];
            if (scenario == "admin-policy")
                claims.Add(new Claim(ClaimTypes.Role, BaseRoles.Admin));

            DateTime now = DateTime.UtcNow;
            string signingKey = scenario == "wrong-key" ? Convert.ToHexString(RandomNumberGenerator.GetBytes(32)) : key;
            JwtSecurityToken jwt = new("Aban360.UserPool.Tests", "Aban360.UserPool.Tests", claims,
                now.AddMinutes(-5), scenario == "expired" ? now.AddMinutes(-1) : now.AddMinutes(5),
                new SigningCredentials(new SymmetricSecurityKey(Encoding.UTF8.GetBytes(signingKey)), SecurityAlgorithms.HmacSha256));
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", new JwtSecurityTokenHandler().WriteToken(jwt));
        }

        using HttpResponseMessage response = await client.SendAsync(request);
        Assert.Equal(expected, response.StatusCode);
        Assert.Equal(scenario is "expired" or "wrong-key" or "no-token" ? 0 : 1, userReads);
        if (scenario is "old-serial" or "inactive-user" or "missing-user")
            Assert.Equal(TokenFailureTypeEnum.Expired, Assert.Single(failures));
        else
            Assert.Empty(failures);
    }
}

[Route("test/userpool")]
[Authorize]
public sealed class UserPoolProbeController : ControllerBase
{
    [HttpGet("user")]
    public IActionResult ReadUser() => Ok();

    [HttpGet("admin")]
    [Authorize(Policy = BaseRoles.Admin)]
    public IActionResult ReadAsAdmin() => Ok();
}

public class QueryStub : DispatchProxy
{
    private Func<MethodInfo, object?[], object> handler = null!;

    internal static T Create<T>(Func<MethodInfo, object?[], object> handler) where T : class
    {
        T stub = DispatchProxy.Create<T, QueryStub>();
        ((QueryStub)(object)stub).handler = handler;
        return stub;
    }

    protected override object Invoke(MethodInfo? targetMethod, object?[]? args) =>
        handler(targetMethod!, args ?? []);
}
