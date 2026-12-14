using Microsoft.AspNetCore.Authorization;
using ATOGRegistration.Application.Helpers;
using ATOGRegistration.Application.Interfaces.Permission;

namespace ATOGRegistration.Infrastructure.Permissions
{
    public class PermissionRequirement : IAuthorizationRequirement
    {
        public string Permission { get; }

        public PermissionRequirement(string permissionSlug)
        {
            Permission = permissionSlug;
        }
    }
    public class PermissionHandler : AuthorizationHandler<PermissionRequirement>
    {
        private readonly IPermissionService _userPermissionService;

        public PermissionHandler(IPermissionService userPermissionService)
        {
            _userPermissionService = userPermissionService;
        }

        protected override async Task HandleRequirementAsync(AuthorizationHandlerContext context, PermissionRequirement requirement)
        {
            // 1. Super-admin bypass (Fast path)
            if (context.User.IsInRole(AppRoles.SuperAdmin))
            {
                context.Succeed(requirement);
                return;
            }

            // 2. The person: Sikkim GO's sub
            var userId = SsoClaims.UserId(context.User);

            if (string.IsNullOrEmpty(userId))
            {
                return; // Not authenticated or missing User ID claim
            }

            // 3. Effective permissions = the person's own (kept here by sub) + the default groups of their Sikkim GO roles
            var roles = UserRoleClaims.GetRoles(context.User);
            var userPermissions = await _userPermissionService.GetUserPermissionsAsync(userId, roles);

            if (userPermissions.IsSuccess &&
                userPermissions.Data != null &&
                userPermissions.Data.Contains(requirement.Permission, StringComparer.OrdinalIgnoreCase))
            {
                context.Succeed(requirement);
            }
        }
    }
}
