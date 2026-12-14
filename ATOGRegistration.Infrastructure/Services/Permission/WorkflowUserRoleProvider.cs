using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using ATOGRegistration.Application.Interfaces.Permission;
using ATOGRegistration.Workflow.Data;

namespace ATOGRegistration.Infrastructure.Services.Permission
{
    /// <summary>
    /// Reads roles from the workflow roles synced tables from the SSO, plus the public roles (Sso:ClaimRoles, e.g.
    /// Citizen, VLE) that only arrive in the claims, so permission groups can be given to them too.
    /// </summary>
    public class WorkflowUserRoleProvider : IUserRoleProvider
    {
        private readonly WorkflowDbContext _context;
        private readonly SsoOptions _sso;

        public WorkflowUserRoleProvider(WorkflowDbContext context, IOptions<SsoOptions> sso)
        {
            _context = context;
            _sso = sso.Value;
        }

        public async Task<List<string>> GetRolesAsync(string userId)
        {
            return await (
                from ur in _context.utblWfUserRoles.AsNoTracking()
                join r in _context.utblWfRoles.AsNoTracking()
                    on ur.RoleId equals r.Id
                where ur.UserId == userId
                    && r.IsActive
                    && r.Name != null
                select r.Name!
            )
            .Distinct()
            .ToListAsync();
        }

        public async Task<List<string>> GetAllRolesAsync()
        {
            var directory = await _context.utblWfRoles
                .AsNoTracking()
                .Where(r => r.IsActive && r.Name != null)
                .Select(r => r.Name!)
                .Distinct()
                .ToListAsync();

            return directory
                .Concat(_sso.ClaimRoles.Where(r => !string.IsNullOrWhiteSpace(r)).Select(r => r.Trim()))
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .OrderBy(r => r)
                .ToList();
        }
    }
}