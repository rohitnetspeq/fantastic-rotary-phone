using ATOGRegistration.Application.Interfaces.Permission;

namespace ATOGRegistration.Infrastructure.Services.Permission
{
    /// <summary>
    /// Roles when people sign in through the sign-on server ("Workflow:Directory:Mode" = Local): the roles synced from
    /// its directory (workflow tables) together with the roles kept here in Identity (e.g. Citizen for accounts made at
    /// first sign-in, or a local administrator).
    /// </summary>
    public class SsoUserRoleProvider : IUserRoleProvider
    {
        private readonly IdentityUserRoleProvider _identity;
        private readonly WorkflowUserRoleProvider _workflow;

        public SsoUserRoleProvider(IdentityUserRoleProvider identity, WorkflowUserRoleProvider workflow)
        {
            _identity = identity;
            _workflow = workflow;
        }

        public async Task<List<string>> GetRolesAsync(string userId) =>
            Union(await _workflow.GetRolesAsync(userId), await _identity.GetRolesAsync(userId));

        public async Task<List<string>> GetAllRolesAsync() =>
            Union(await _workflow.GetAllRolesAsync(), await _identity.GetAllRolesAsync()).OrderBy(r => r).ToList();

        private static List<string> Union(List<string> first, List<string> second) =>
            first.Concat(second).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
    }
}
