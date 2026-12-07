using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using Aban360.Common.Extensions;
using Aban360.UserPool.Application.Features.Auth.Services;
using Aban360.UserPool.Domain.Features.Auth.Dto.Commands;
using Aban360.UserPool.Domain.Features.Auth.Dto.Queries;
using Aban360.UserPool.Domain.Features.Auth.Entities;
using Aban360.UserPool.Persistence.Features.Auth.Queries.Contracts;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.IdentityModel.Tokens;
using Xunit;

namespace Aban360.UserPool.Tests;

public sealed class RefreshTokenTests
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ValidRefreshLooksUpTheHashAndExpiredOrUnknownRefreshIsRejected(bool bridge)
    {
        string key = Convert.ToHexString(RandomNumberGenerator.GetBytes(32));
        IConfiguration configuration = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["BearerTokens:Key"] = key,
            ["ConnectionStrings:DefaultConnection"] = HostRegistration.IsolatedConnection,
            ["ConnectionStrings:ReportConnection"] = HostRegistration.IsolatedConnection,
        }).Build();
        const string activeSerial = "test-active-refresh";
        const string formerSerial = "test-removed-refresh";
        string activeHash = await SecurityOperations.GetSha256Hash(activeSerial);
        string formerHash = await SecurityOperations.GetSha256Hash(formerSerial);
        UserToken stored = new() { RefreshTokenIdHash = activeHash };
        List<string> lookups = [];

        ServiceCollection services = new();
        services.AddSingleton(configuration);
        services.AddLogging();
        services.AddHttpContextAccessor();
        services.Configure<BearerTokenOptions>(configuration.GetSection("BearerTokens"));
        HostRegistration.AddDependencies(services, configuration, bridge);
        services.Replace(ServiceDescriptor.Scoped<ITokenStoreQueryService>(_ =>
            QueryStub.Create<ITokenStoreQueryService>((method, args) =>
            {
                Assert.Equal(nameof(ITokenStoreQueryService.Get), method.Name);
                string hash = Assert.IsType<string>(Assert.Single(args));
                lookups.Add(hash);
                return Task.FromResult(hash == activeHash ? stored : null);
            })));

        using ServiceProvider provider = services.BuildServiceProvider(new ServiceProviderOptions { ValidateScopes = true });
        using IServiceScope scope = provider.CreateScope();
        IUserTokenService tokenService = scope.ServiceProvider.GetRequiredService<IUserTokenService>();

        Assert.Same(stored, await tokenService.FindByRefreshAsync(SignedRefresh(activeSerial, expiresInMinutes: 5), CancellationToken.None));
        Assert.Null(await tokenService.FindByRefreshAsync(SignedRefresh(activeSerial, expiresInMinutes: -1), CancellationToken.None));
        Assert.Null(await tokenService.FindByRefreshAsync(SignedRefresh(formerSerial, expiresInMinutes: 5), CancellationToken.None));
        Assert.Equal(new[] { activeHash, formerHash }, lookups);

        RefreshToken SignedRefresh(string serial, int expiresInMinutes)
        {
            DateTime now = DateTime.UtcNow;
            JwtSecurityToken jwt = new(claims: [new Claim(ClaimTypes.SerialNumber, serial)],
                notBefore: now.AddMinutes(-5), expires: now.AddMinutes(expiresInMinutes),
                signingCredentials: new SigningCredentials(
                    new SymmetricSecurityKey(Encoding.UTF8.GetBytes(key)), SecurityAlgorithms.HmacSha256));
            return new RefreshToken(new JwtSecurityTokenHandler().WriteToken(jwt));
        }
    }
}
