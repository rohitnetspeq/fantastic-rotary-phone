using Microsoft.EntityFrameworkCore;
using ATOGRegistration.Application.Interfaces.Permission;
using ATOGRegistration.Workflow.Data;

namespace ATOGRegistration.Infrastructure.Services.Permission
{
    /// <summary>
    /// Reads roles from the workflow roles synced tables from the SSO.
    /// </summary>
    public class WorkflowUserRoleProvider : IUserRoleProvider
    {
        private readonly WorkflowDbContext _context;

        public WorkflowUserRoleProvider(WorkflowDbContext context)
        {
            _context = context;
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
            return await _context.utblWfRoles
                .AsNoTracking()
                .Where(r => r.IsActive && r.Name != null)
                .Select(r => r.Name!)
                .Distinct()
                .OrderBy(r => r)
                .ToListAsync();
        }
    }
}