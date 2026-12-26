using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;

namespace ATOGRegistration.Web.Services.Permission
{
    /// <summary>
    /// Opens a Web controller or action only to holders of a permission key (commas = any of the keys), the same keys the
    /// API checks. The roles in Sso:SuperAdminRoles pass every key. Not signed in: sign-in; signed in without it: access denied.
    ///
    ///   [RequirePermission(PlatformPermissions.ManageBranding)]
    /// </summary>
    [AttributeUsage(AttributeTargets.Class | AttributeTargets.Method, AllowMultiple = true)]
    public class RequirePermissionAttribute : TypeFilterAttribute
    {
        public RequirePermissionAttribute(string permissionKeys) : base(typeof(RequirePermissionFilter))
        {
            Arguments = new object[] { permissionKeys };
        }

        private class RequirePermissionFilter : IAsyncAuthorizationFilter
        {
            private readonly string[] _keys;
            private readonly IUserPermissions _permissions;

            public RequirePermissionFilter(string permissionKeys, IUserPermissions permissions)
            {
                _keys = permissionKeys.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
                _permissions = permissions;
            }

            public async Task OnAuthorizationAsync(AuthorizationFilterContext context)
            {
                if (context.HttpContext.User.Identity?.IsAuthenticated != true)
                {
                    context.Result = new ChallengeResult();
                    return;
                }

                if (!await _permissions.HasAnyAsync(_keys))
                    context.Result = new ForbidResult();
            }
        }
    }
}
