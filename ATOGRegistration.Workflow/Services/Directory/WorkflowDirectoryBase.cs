using Microsoft.EntityFrameworkCore;
using ATOGRegistration.Workflow.Data;
using ATOGRegistration.Workflow.Interfaces.Adapters;
using ATOGRegistration.Workflow.Models.Dtos.Adapters;
using ATOGRegistration.Workflow.Models.Dtos.Directory;
using ATOGRegistration.Workflow.Models.Enums;

namespace ATOGRegistration.Workflow.Services.Directory
{
    /// <summary>A user as the built-in directories see them (projection target, translated to SQL).</summary>
    public sealed class DirectoryUserRow
    {
        public string Id { get; set; } = string.Empty;
        public string DisplayName { get; set; } = string.Empty;
        public string? Email { get; set; }
        public string? Mobile { get; set; }
        public bool IsActive { get; set; }
    }

    /// <summary>
    /// Assignment rules over a user table, a role table and the workflow's own zone table (utblWfUserZones).
    /// Built-in directories have no permission keys: a rule that needs one matches nobody.
    /// </summary>
    public abstract class WorkflowDirectoryBase : IWorkflowDirectory
    {
        private const int MaxEligibleUsers = 500;

        protected WorkflowDirectoryBase(WorkflowDbContext db)
        {
            Db = db;
        }

        protected WorkflowDbContext Db { get; }

        public abstract WfDirectoryMode Mode { get; }

        /// <summary>Every user, active or not.</summary>
        public abstract IQueryable<DirectoryUserRow> Users();

        /// <summary>Ids of users holding any of the roles (active roles only).</summary>
        public abstract IQueryable<string> UserIdsInRoles(IReadOnlyCollection<string> roles);

        /// <summary>Active roles of each user.</summary>
        public abstract Task<Dictionary<string, List<DirectoryUserRoleDto>>> GetUserRolesAsync(IReadOnlyCollection<string> userIds, CancellationToken cancellationToken = default);

        public abstract Task<IReadOnlyList<DirectoryRoleDto>> ListRolesAsync(CancellationToken cancellationToken = default);

        public abstract Task<IReadOnlyList<LookupItem>> GetRolesAsync(CancellationToken cancellationToken = default);

        public async Task<bool> CanActAsync(string userId, AssignmentRule rule, ZoneRef zone, CancellationToken cancellationToken = default)
        {
            if (string.IsNullOrEmpty(userId))
                return false;

            var query = await EligibleAsync(rule, zone, cancellationToken);
            return query != null && await query.AnyAsync(u => u.Id == userId, cancellationToken);
        }

        public async Task<IReadOnlyList<WorkflowUser>> FindEligibleUsersAsync(AssignmentRule rule, ZoneRef zone, CancellationToken cancellationToken = default)
        {
            var query = await EligibleAsync(rule, zone, cancellationToken);
            if (query == null)
                return Array.Empty<WorkflowUser>();

            return await ToWorkflowUsers(query).Take(MaxEligibleUsers).ToListAsync(cancellationToken);
        }

        public async Task<WorkflowUserAccess> GetUserAccessAsync(string userId, CancellationToken cancellationToken = default)
        {
            var roles = await GetUserRolesAsync(new[] { userId }, cancellationToken);
            var zones = await Db.utblWfUserZones.AsNoTracking()
                .Where(z => z.UserId == userId)
                .ToListAsync(cancellationToken);

            return new WorkflowUserAccess
            {
                Roles = roles.TryGetValue(userId, out var mine) ? mine.Select(r => r.Name).ToList() : new List<string>(),
                Permissions = Array.Empty<string>(),
                DistrictIds = zones.Where(z => z.ZoneLevel == WfZoneLevel.District && z.DistrictID != null).Select(z => z.DistrictID!.Value).ToList(),
                BlockIds = zones.Where(z => z.ZoneLevel == WfZoneLevel.Block && z.BlockID != null).Select(z => z.BlockID!.Value).ToList(),
                GpuIds = zones.Where(z => z.ZoneLevel == WfZoneLevel.GPU && z.GPUID != null).Select(z => z.GPUID!.Value).ToList()
            };
        }

        public Task<WorkflowUser?> GetUserAsync(string userId, CancellationToken cancellationToken = default) =>
            ToWorkflowUsers(Users().Where(u => u.Id == userId)).FirstOrDefaultAsync(cancellationToken);

        public async Task<IReadOnlyList<WorkflowUser>> SearchUsersAsync(string term, int take = 20, CancellationToken cancellationToken = default)
        {
            return await ToWorkflowUsers(Search(Users().Where(u => u.IsActive), term))
                .OrderBy(u => u.DisplayName)
                .Take(take)
                .ToListAsync(cancellationToken);
        }

        public Task<IReadOnlyList<LookupItem>> GetPermissionsAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult<IReadOnlyList<LookupItem>>(Array.Empty<LookupItem>());

        public static IQueryable<DirectoryUserRow> Search(IQueryable<DirectoryUserRow> users, string? term)
        {
            if (string.IsNullOrWhiteSpace(term))
                return users;

            term = term.Trim();
            return users.Where(u => u.DisplayName.Contains(term) || (u.Email != null && u.Email.Contains(term))
                || (u.Mobile != null && u.Mobile.Contains(term)) || u.Id == term);
        }

        /// <summary>Active users matching the rule's user, roles and zone. Null when nobody can match.</summary>
        private async Task<IQueryable<DirectoryUserRow>?> EligibleAsync(AssignmentRule rule, ZoneRef zone, CancellationToken cancellationToken)
        {
            if (!string.IsNullOrEmpty(rule.PermissionKey))
                return null;

            var query = Users().Where(u => u.IsActive);

            if (!string.IsNullOrEmpty(rule.UserId))
                query = query.Where(u => u.Id == rule.UserId);

            if (rule.Roles.Count > 0)
            {
                var inRoles = UserIdsInRoles(rule.Roles);
                query = query.Where(u => inRoles.Contains(u.Id));
            }

            if (rule.ZoneLevel == WfZoneLevel.State)
                return query;

            var zoneId = zone.IdAt(rule.ZoneLevel);
            if (zoneId == null)
                return null;

            // Zones live in the workflow's tables, users possibly in another context: match by id list
            var zones = Db.utblWfUserZones.Where(z => z.ZoneLevel == rule.ZoneLevel);
            zones = rule.ZoneLevel switch
            {
                WfZoneLevel.District => zones.Where(z => z.DistrictID == zoneId),
                WfZoneLevel.Block => zones.Where(z => z.BlockID == zoneId),
                _ => zones.Where(z => z.GPUID == zoneId)
            };
            var userIds = await zones.Select(z => z.UserId).Distinct().ToListAsync(cancellationToken);

            return query.Where(u => userIds.Contains(u.Id));
        }

        private static IQueryable<WorkflowUser> ToWorkflowUsers(IQueryable<DirectoryUserRow> users) =>
            users.Select(u => new WorkflowUser { UserId = u.Id, DisplayName = u.DisplayName, Email = u.Email });
    }
}
