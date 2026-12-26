using Microsoft.EntityFrameworkCore;
using Platform.Workflow.Data;

namespace Platform.Infrastructure.Services;

/// <summary>Use the same live workflow directory membership as the statistics procedure.</summary>
public static class OfficerDashboardAccess
{
    public static Task<bool> HasRoleAsync(WorkflowDbContext db, string userId, string roleName)
    {
        return (from membership in db.utblWfUserRoles
                join role in db.utblWfRoles on membership.RoleId equals role.Id
                join user in db.utblWfUsers on membership.UserId equals user.Id
                where membership.UserId == userId && user.IsActive && role.IsActive && role.Name == roleName
                select membership.UserId).AnyAsync();
    }
}
