using Microsoft.EntityFrameworkCore;
using ATOGRegistration.Workflow.Data;
using ATOGRegistration.Workflow.Models.Dtos.Adapters;
using ATOGRegistration.Workflow.Models.Dtos.Directory;
using ATOGRegistration.Workflow.Models.Enums;

namespace ATOGRegistration.Workflow.Services.Directory
{
    /// <summary>Users and roles straight from the host's ASP.NET Identity tables; zones from the workflow's table.</summary>
    public class IdentityWorkflowDirectory : WorkflowDirectoryBase
    {
        private readonly WorkflowIdentityDbContext _identity;

        public IdentityWorkflowDirectory(WorkflowDbContext db, WorkflowIdentityDbContext identity) : base(db)
        {
            _identity = identity;
        }

        public override WfDirectoryMode Mode => WfDirectoryMode.Identity;

        public override IQueryable<DirectoryUserRow> Users() =>
            _identity.Users.AsNoTracking().Select(u => new DirectoryUserRow
            {
                Id = u.Id,
                DisplayName = u.DisplayName ?? u.UserName ?? u.Id,
                Email = u.Email,
                Mobile = u.PhoneNumber,
                IsActive = u.IsActive
            });

        public override IQueryable<string> UserIdsInRoles(IReadOnlyCollection<string> roles)
        {
            var names = roles.ToList();
            return from ur in _identity.UserRoles
                   join r in _identity.Roles on ur.RoleId equals r.Id
                   where r.Name != null && names.Contains(r.Name)
                   select ur.UserId;
        }

        public override async Task<Dictionary<string, List<DirectoryUserRoleDto>>> GetUserRolesAsync(IReadOnlyCollection<string> userIds, CancellationToken cancellationToken = default)
        {
            var ids = userIds.ToList();
            var rows = await (from ur in _identity.UserRoles.AsNoTracking()
                              join r in _identity.Roles on ur.RoleId equals r.Id
                              where ids.Contains(ur.UserId) && r.Name != null
                              select new { ur.UserId, Name = r.Name! })
                .ToListAsync(cancellationToken);

            return rows
                .GroupBy(r => r.UserId)
                .ToDictionary(g => g.Key, g => g
                    .OrderBy(r => r.Name)
                    .Select(r => new DirectoryUserRoleDto { Name = r.Name })
                    .ToList());
        }

        public override async Task<IReadOnlyList<DirectoryRoleDto>> ListRolesAsync(CancellationToken cancellationToken = default)
        {
            return await _identity.Roles.AsNoTracking()
                .Where(r => r.Name != null)
                .OrderBy(r => r.Name)
                .Select(r => new DirectoryRoleDto
                {
                    Name = r.Name!,
                    IsActive = true,
                    UserCount = _identity.UserRoles.Count(ur => ur.RoleId == r.Id)
                })
                .ToListAsync(cancellationToken);
        }

        public override async Task<IReadOnlyList<LookupItem>> GetRolesAsync(CancellationToken cancellationToken = default)
        {
            return await _identity.Roles.AsNoTracking()
                .Where(r => r.Name != null)
                .OrderBy(r => r.Name)
                .Select(r => new LookupItem { Value = r.Name!, Text = r.Name! })
                .ToListAsync(cancellationToken);
        }
    }
}
