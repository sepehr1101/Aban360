using System.Security.Claims;
using Aban360.Api.Controllers.V1.SystemPool.Settings;
using Aban360.Common.ApplicationUser;
using Aban360.SystemPool.Application.Features.Settings.Services;
using Aban360.SystemPool.Domain.Features.Settings.Dto.Output;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Xunit;

public sealed class BillIssuanceSettingsControllerTests
{
    [Theory]
    [InlineData("operator", false)]
    [InlineData("Admin", true)]
    public async Task OnlyAdminsCanReadAndUpdateSettings(string role, bool allowed)
    {
        Guid userId = Guid.NewGuid();
        BillIssuanceSettings settings = new(false, true);
        int calls = 0;
        IBillIssuanceSettingsService service = (IBillIssuanceSettingsService)Stub.For(
            typeof(IBillIssuanceSettingsService), (method, args) =>
            {
                calls++;
                if (method.Name == nameof(IBillIssuanceSettingsService.UpdateAsync))
                {
                    Assert.Equal(settings, args[0]);
                    Assert.Equal(userId, Assert.IsAssignableFrom<IAppUser>(args[1]).UserId);
                }

                return Task.FromResult(settings);
            });

        BillIssuanceSettingsController controller = new(service)
        {
            ControllerContext = new ControllerContext
            {
                HttpContext = new DefaultHttpContext
                {
                    User = new ClaimsPrincipal(new ClaimsIdentity(
                        [new Claim(ClaimTypes.Role, role), new Claim(ClaimTypes.UserData, userId.ToString())], "Test"))
                }
            }
        };
        IActionResult get = await controller.Get(CancellationToken.None);
        IActionResult put = await controller.Put(new(false, true), CancellationToken.None);

        if (allowed)
        {
            Assert.IsType<OkObjectResult>(get);
            Assert.IsType<OkObjectResult>(put);
            Assert.Equal(2, calls);
        }
        else
        {
            Assert.IsType<ForbidResult>(get);
            Assert.IsType<ForbidResult>(put);
            Assert.Equal(0, calls);
        }
    }
}
