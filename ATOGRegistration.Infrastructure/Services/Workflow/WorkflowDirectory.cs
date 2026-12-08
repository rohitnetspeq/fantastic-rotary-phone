using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using ATOGRegistration.Domain.Enums;
using ATOGRegistration.Infrastructure.Data;
using ATOGRegistration.Workflow.Interfaces.Adapters;
using ATOGRegistration.Workflow.Data;
using ATOGRegistration.Workflow.Models.Dtos.Adapters;
using ATOGRegistration.Workflow.Models.Enums;

namespace ATOGRegistration.Infrastructure.Services.Workflow
{
    /// <summary>
    /// Resolves identity roles, permissions, legacy zone assignments, and workflow jurisdiction assignments`r`n    /// into one effective access result for consumers.
    /// </summary>
    public class WorkflowDirectory : IWorkflowDirectory
    {
        private const int MaxEligibleUsers = 500;

        private readonly ApplicationDbContext _dbContext;
        private readonly WorkflowDbContext? _workflowDbContext;

        public WorkflowDirectory(ApplicationDbContext dbContext, WorkflowDbContext? workflowDbContext = null)
        {
            _dbContext = dbContext;
            _workflowDbContext = workflowDbContext;
        }

        public async Task<bool> CanActAsync(string userId, AssignmentRule rule, ZoneRef zone, CancellationToken cancellationToken = default)
        {
            if (string.IsNullOrEmpty(userId))
                return false;

            var query = BuildEligibleUsersQuery(rule, zone);
            if (query == null)
                return false;

            if (!await query.AnyAsync(u => u.Id == userId, cancellationToken))
                return false;

            if (string.IsNullOrEmpty(rule.PermissionKey))
                return true;

            return await UsersWithPermission(rule.PermissionKey).AnyAsync(id => id == userId, cancellationToken);
        }

        public async Task<IReadOnlyList<WorkflowUser>> FindEligibleUsersAsync(AssignmentRule rule, ZoneRef zone, CancellationToken cancellationToken = default)
        {
            var query = BuildEligibleUsersQuery(rule, zone);
            if (query == null)
                return Array.Empty<WorkflowUser>();

            // Filter by permission before the cap, so permitted users past the first MaxEligibleUsers are not lost
            if (!string.IsNullOrEmpty(rule.PermissionKey))
            {
                var permitted = UsersWithPermission(rule.PermissionKey);
                query = query.Where(u => permitted.Contains(u.Id));
            }

            return await ProjectUsers(query).Take(MaxEligibleUsers).ToListAsync(cancellationToken);
        }

        public async Task<WorkflowUserAccess> GetUserAccessAsync(string userId, CancellationToken cancellationToken = default)
        {
            var roles = await _dbContext.UserRoles
                .Where(ur => ur.UserId == userId)
                .Join(_dbContext.Roles, ur => ur.RoleId, r => r.Id, (ur, r) => r.Name!)
                .ToListAsync(cancellationToken);

            var permissions = await _dbContext.utblAppUserPermissions
                .Where(p => p.UserId == userId)
                .Select(p => p.PermissionKey)
                .Union(GroupPermissions().Where(g => g.UserId == userId).Select(g => g.PermissionKey))
                .ToListAsync(cancellationToken);

            var workflowZones = _workflowDbContext == null
                ? new List<ATOGRegistration.Workflow.Models.Entities.utblWfUserZone>()
                : await _workflowDbContext.utblWfUserZones.AsNoTracking()
                    .Where(zone => zone.UserId == userId)
                    .ToListAsync(cancellationToken);
            var officialZones = await _dbContext.utblOfficialZoneMappings.AsNoTracking()
                .Where(zone => zone.OfficialID == userId)
                .ToListAsync(cancellationToken);

            var districtIds = workflowZones.Where(zone => (ZoneLevel)zone.ZoneLevel == ZoneLevel.District && zone.DistrictID.HasValue)
                .Select(zone => zone.DistrictID!.Value)
                .Concat(officialZones.Where(zone => (ZoneLevel)zone.ZoneLevel == ZoneLevel.District && zone.DistrictID.HasValue).Select(zone => zone.DistrictID!.Value))
                .Distinct().ToList();
            var blockIds = workflowZones.Where(zone => (ZoneLevel)zone.ZoneLevel == ZoneLevel.Block && zone.BlockID.HasValue)
                .Select(zone => zone.BlockID!.Value)
                .Concat(officialZones.Where(zone => (ZoneLevel)zone.ZoneLevel == ZoneLevel.Block && zone.BlockID.HasValue).Select(zone => zone.BlockID!.Value))
                .Distinct().ToList();
            var gpuIds = workflowZones.Where(zone => (ZoneLevel)zone.ZoneLevel == ZoneLevel.GPU && zone.GPUID.HasValue)
                .Select(zone => zone.GPUID!.Value)
                .Concat(officialZones.Where(zone => (ZoneLevel)zone.ZoneLevel == ZoneLevel.GPU && zone.GPUID.HasValue).Select(zone => zone.GPUID!.Value))
                .Distinct().ToList();

            return new WorkflowUserAccess
            {
                Roles = roles,
                Permissions = permissions,
                DistrictIds = districtIds,
                BlockIds = blockIds,
                GpuIds = gpuIds
            };
        }

        public Task<WorkflowUser?> GetUserAsync(string userId, CancellationToken cancellationToken = default)
        {
            return ProjectUsers(_dbContext.Users.Where(u => u.Id == userId))
                .FirstOrDefaultAsync(cancellationToken);
        }

        public async Task<IReadOnlyList<WorkflowUser>> SearchUsersAsync(string term, int take = 20, CancellationToken cancellationToken = default)
        {
            var query = ActiveUsers();

            if (!string.IsNullOrWhiteSpace(term))
            {
                term = term.Trim();
                // The id too, so the designer can show the name of a user picked earlier
                query = query.Where(u =>
                    u.Id == term ||
                    u.UserName!.Contains(term) ||
                    u.Email!.Contains(term) ||
                    EF.Property<string>(u, "ProfileName").Contains(term));
            }

            return await ProjectUsers(query)
                .OrderBy(u => u.DisplayName)
                .Take(take)
                .ToListAsync(cancellationToken);
        }

        public async Task<IReadOnlyList<LookupItem>> GetRolesAsync(CancellationToken cancellationToken = default)
        {
            return await _dbContext.Roles
                .AsNoTracking()
                .OrderBy(r => r.Name)
                .Select(r => new LookupItem { Value = r.Name!, Text = r.Name! })
                .ToListAsync(cancellationToken);
        }

        public async Task<IReadOnlyList<LookupItem>> GetPermissionsAsync(CancellationToken cancellationToken = default)
        {
            var permissions = await _dbContext.utblAppPermissions
                .AsNoTracking()
                .Select(p => new { p.PermissionKey, p.Description })
                .ToListAsync(cancellationToken);

            return permissions
                .GroupBy(p => p.PermissionKey)
                .OrderBy(g => g.Key)
                .Select(g => new LookupItem { Value = g.Key, Text = g.First().Description })
                .ToList();
        }

        /// <summary>Active users matching the rule's user, roles and zone. Null when the zone cannot be resolved.</summary>
        private IQueryable<IdentityUser>? BuildEligibleUsersQuery(AssignmentRule rule, ZoneRef zone)
        {
            var query = ActiveUsers();

            if (!string.IsNullOrEmpty(rule.UserId))
                query = query.Where(u => u.Id == rule.UserId);

            if (rule.Roles.Count > 0)
            {
                var roles = rule.Roles.ToList();
                query = query.Where(u => _dbContext.UserRoles
                    .Join(_dbContext.Roles, ur => ur.RoleId, r => r.Id, (ur, r) => new { ur.UserId, r.Name })
                    .Any(x => x.UserId == u.Id && roles.Contains(x.Name!)));
            }

            // A zone is checked from the Jurisdictions mappings before the directory is asked (with the zone taken
            // off); a zone still here belongs to a level with no values yet, which nobody covers
            return rule.ZoneLevel == WfZoneLevel.State ? query : null;
        }

        /// <summary>Ids of users who hold the permission directly or through an active permission group.</summary>
        private IQueryable<string> UsersWithPermission(string permissionKey)
        {
            return _dbContext.utblAppUserPermissions
                .Where(p => p.PermissionKey == permissionKey)
                .Select(p => p.UserId)
                .Union(GroupPermissions().Where(g => g.PermissionKey == permissionKey).Select(g => g.UserId));
        }

        /// <summary>Permissions users get from their active permission groups (as in PermissionService).</summary>
        private IQueryable<GroupPermission> GroupPermissions()
        {
            return from userGroup in _dbContext.utblAppUserPermissionGroups
                   join permissionGroup in _dbContext.utblAppPermissionGroups on userGroup.GroupID equals permissionGroup.GroupID
                   join groupDetail in _dbContext.utblAppPermissionGroupDetails on permissionGroup.GroupID equals groupDetail.GroupID
                   where permissionGroup.IsActive
                   select new GroupPermission { UserId = userGroup.UserId, PermissionKey = groupDetail.PermissionKey };
        }

        private IQueryable<IdentityUser> ActiveUsers()
        {
            return _dbContext.Users
                .AsNoTracking()
                .Where(u => EF.Property<bool>(u, "IsActive"));
        }

        private static IQueryable<WorkflowUser> ProjectUsers(IQueryable<IdentityUser> query)
        {
            return query.Select(u => new WorkflowUser
            {
                UserId = u.Id,
                DisplayName = EF.Property<string>(u, "ProfileName") ?? u.UserName ?? u.Id,
                Email = u.Email
            });
        }

        private sealed class GroupPermission
        {
            public string UserId { get; set; } = string.Empty;
            public string PermissionKey { get; set; } = string.Empty;
        }
    }
}
