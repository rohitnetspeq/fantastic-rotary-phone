using Microsoft.EntityFrameworkCore;
using ATOGRegistration.Workflow.Data;
using ATOGRegistration.Workflow.Models.Dtos.Adapters;
using ATOGRegistration.Workflow.Models.Dtos.Directory;
using ATOGRegistration.Workflow.Models.Enums;

namespace ATOGRegistration.Workflow.Services.Directory
{
    /// <summary>Users and roles from the workflow's own tables (filled by the sign-on sync, sign-ins and administrators).</summary>
    public class LocalWorkflowDirectory : WorkflowDirectoryBase
    {
        public LocalWorkflowDirectory(WorkflowDbContext db) : base(db)
        {
        }

        public override WfDirectoryMode Mode => WfDirectoryMode.Local;

        public override IQueryable<DirectoryUserRow> Users() =>
            Db.utblWfUsers.AsNoTracking().Select(u => new DirectoryUserRow
            {
                Id = u.Id,
                DisplayName = u.DisplayName,
                Email = u.Email,
                Mobile = u.Mobile,
                IsActive = u.IsActive
            });

        public override IQueryable<string> UserIdsInRoles(IReadOnlyCollection<string> roles)
        {
            var names = roles.ToList();
            return Db.utblWfUserRoles
                .Where(ur => ur.Role.IsActive && names.Contains(ur.Role.Name))
                .Select(ur => ur.UserId);
        }

        public override async Task<Dictionary<string, List<DirectoryUserRoleDto>>> GetUserRolesAsync(IReadOnlyCollection<string> userIds, CancellationToken cancellationToken = default)
        {
            var ids = userIds.ToList();
            var rows = await Db.utblWfUserRoles.AsNoTracking()
                .Where(ur => ids.Contains(ur.UserId) && ur.Role.IsActive)
                .Select(ur => new { ur.UserId, ur.Role.Name, ur.Source })
                .ToListAsync(cancellationToken);

            return rows
                .GroupBy(r => r.UserId)
                .ToDictionary(g => g.Key, g => g
                    .OrderBy(r => r.Name)
                    .Select(r => new DirectoryUserRoleDto { Name = r.Name, Source = r.Source })
                    .ToList());
        }

        public override async Task<IReadOnlyList<DirectoryRoleDto>> ListRolesAsync(CancellationToken cancellationToken = default)
        {
            return await Db.utblWfRoles.AsNoTracking()
                .OrderBy(r => r.Name)
                .Select(r => new DirectoryRoleDto
                {
                    Id = r.Id,
                    Name = r.Name,
                    Description = r.Description,
                    Source = r.Source,
                    IsActive = r.IsActive,
                    UserCount = r.Users.Count(ur => ur.User.IsActive)
                })
                .ToListAsync(cancellationToken);
        }

        public override async Task<IReadOnlyList<LookupItem>> GetRolesAsync(CancellationToken cancellationToken = default)
        {
            return await Db.utblWfRoles.AsNoTracking()
                .Where(r => r.IsActive)
                .OrderBy(r => r.Name)
                .Select(r => new LookupItem { Value = r.Name, Text = r.Name })
                .ToListAsync(cancellationToken);
        }
    }
}
