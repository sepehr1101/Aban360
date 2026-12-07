using Aban360.Common.ApplicationUser;
using Aban360.UserPool.Persistence.Features.Auth.Queries.Contracts;

namespace Aban360.OldCalcPool.Application.Features.WaterReturn.Handlers.Commands.Implementations
{
    internal static class RepeatReturnPermission
    {
        private const int RepeatReturnRoleId = 64;

        public static async Task<bool> IsAllowed(IAppUser appUser, IUserRoleQueryService userRoleQueryService)
        {
            return appUser.IsAdmin || (await userRoleQueryService.GetIncludeRoles(appUser.UserId))
                .Any(userRole => userRole.RoleId == RepeatReturnRoleId && userRole.Role is { ValidTo: null });
        }
    }
}
