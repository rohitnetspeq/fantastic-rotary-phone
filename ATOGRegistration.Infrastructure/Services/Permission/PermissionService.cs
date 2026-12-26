using Microsoft.EntityFrameworkCore;
using ATOGRegistration.Application.DTOs.PermissionMatrix;
using ATOGRegistration.Application.Interfaces;
using ATOGRegistration.Application.Interfaces.Permission;
using ATOGRegistration.Caching;
using ATOGRegistration.Domain.Entities.Permission;
using ATOGRegistration.Infrastructure.Data;
using ATOGRegistration.Shared.Models;

namespace ATOGRegistration.Infrastructure.Services.Permission
{
    public class PermissionService : IPermissionService
    {
        private readonly ApplicationDbContext _context;
        private readonly ICacheService _cacheService;
        private readonly IUserRoleProvider _roleProvider;
        private readonly IAccountService _accountService;

        public PermissionService(ApplicationDbContext context, ICacheService cacheService, IUserRoleProvider roleProvider, 
            IAccountService accountService)
        {
            _context = context;
            _cacheService = cacheService;
            _roleProvider = roleProvider;
            _accountService = accountService;
        }

        public async Task<Result<IEnumerable<AppPermissionListItemDto>>> GetAppEndpointPermissionsAsync()
        {
            try
            {
                var permissions = await _context.utblAppPermissions.ToListAsync();

                var permission_dto = permissions.Select(x => new AppPermissionListItemDto()
                {
                    PermissionID = x.PermissionID,
                    PermissionKey = x.PermissionKey,
                    Description = x.Description,
                    Category = x.Category,
                    RoutePath = x.RoutePath,
                }).ToList();

                return Result<IEnumerable<AppPermissionListItemDto>>.Succeed(permission_dto);
            }
            catch (Exception ex)
            {
                return Result<IEnumerable<AppPermissionListItemDto>>.Fail($"Error: {ex.Message}");
            }
        }
        public async Task<Result<AppPermissionListItemDto>> GetAppEndpointPermissionByIDAsync(int id)
        {
            try
            {
                var permission = await _context.utblAppPermissions.Where(x => x.PermissionID == id).FirstOrDefaultAsync();

                if (permission == null)
                {
                    return Result<AppPermissionListItemDto>.Fail($"Invalid permission");
                }
                var permissionDto = new AppPermissionListItemDto()
                {
                    PermissionID = permission.PermissionID,
                    PermissionKey = permission.PermissionKey,
                    Description = permission.Description,
                    Category = permission.Category,
                    RoutePath = permission.RoutePath,
                };
                return Result<AppPermissionListItemDto>.Succeed(permissionDto);
            }
            catch (Exception ex)
            {
                return Result<AppPermissionListItemDto>.Fail($"Error: {ex.Message}");
            }
        }
        public async Task<Result> UpdateAppEndpointPermissionAsync(AppPermissionUpdateDto model)
        {
            try
            {
                var currentPermission = await _context.utblAppPermissions.FindAsync(model.PermissionID);
                if (currentPermission == null)
                {
                    return Result.Fail("Invalid permission details");
                }

                currentPermission.PermissionKey = model.PermissionKey;
                _context.utblAppPermissions.Update(currentPermission);
                await _context.SaveChangesAsync();

                return Result.Succeed();
            }
            catch (Exception ex)
            {
                return Result.Fail($"Error: {ex.Message}");
            }
        }
        public async Task<Result<IEnumerable<AppPermissionListItemDto>>> GetAppEndpointPermissionsByKeyAsync(string permissionKey)
        {
            try
            {
                var permissions = await _context.utblAppPermissions.Where(x => x.PermissionKey == permissionKey).ToListAsync();

                var permission_dto = permissions.Select(x => new AppPermissionListItemDto()
                {
                    PermissionID = x.PermissionID,
                    PermissionKey = x.PermissionKey,
                    Description = x.Description,
                    Category = x.Category,
                    RoutePath = x.RoutePath,
                }).ToList();

                return Result<IEnumerable<AppPermissionListItemDto>>.Succeed(permission_dto);
            }
            catch (Exception ex)
            {
                return Result<IEnumerable<AppPermissionListItemDto>>.Fail($"Error: {ex.Message}");
            }
        }
        public async Task<Result<List<string>>> GetDistinctAppPermissionKeyAsync()
        {
            var permissionKeys = await _context.utblAppPermissions.Select(x => x.PermissionKey).Distinct().ToListAsync();
            return Result<List<string>>.Succeed(permissionKeys);
        }
        public async Task<Result<IEnumerable<AppPermissionKeyGroupDto>>> GetAppPermissionKeyGroupAsync()
        {
            try
            {
                var keyGroups = new List<AppPermissionKeyGroupDto>();

                var permissionKeys = await _context.utblAppPermissions.Select(x => x.PermissionKey).Distinct().ToListAsync();

                foreach (var item in permissionKeys)
                {
                    AppPermissionKeyGroupDto keyGroup = new AppPermissionKeyGroupDto();
                    keyGroup.PermissionKey = item;
                    keyGroup.Permissions = await _context.utblAppPermissions.Where(x => x.PermissionKey == item).Select(x => new AppPermissionListItemDto()
                    {
                        PermissionID = x.PermissionID,
                        PermissionKey = x.PermissionKey,
                        Description = x.Description,
                        Category = x.Category,
                        RoutePath = x.RoutePath,
                    }).ToListAsync();

                    keyGroups.Add(keyGroup);
                }

                return Result<IEnumerable<AppPermissionKeyGroupDto>>.Succeed(keyGroups);
            }
            catch (Exception ex)
            {
                return Result<IEnumerable<AppPermissionKeyGroupDto>>.Fail($"Error: {ex.Message}");
            }
        }



        //public async Task<Result<List<string>>> GetUserPermissionsAsync(string userId)
        //{
        //    string cacheKey = $"permission:{userId}";

        //    // 1. Get cached effective permissions
        //    var cachedResult = await _cacheService.GetAsync<List<string>>(cacheKey);

        //    if (cachedResult != null)
        //    {
        //        return Result<List<string>>.Succeed(cachedResult);
        //    }

        //    // 2. Get directly assigned permissions
        //    var directPermissions = await _context.utblAppUserPermissions
        //        .Where(x => x.UserId == userId)
        //        .Select(x => x.PermissionKey)
        //        .ToListAsync();

        //    // 3. Get permissions inherited from assigned active groups
        //    var groupPermissions = await (
        //        from userGroup in _context.utblAppUserPermissionGroups
        //        join permissionGroup in _context.utblAppPermissionGroups
        //            on userGroup.GroupID equals permissionGroup.GroupID
        //        join groupDetail in _context.utblAppPermissionGroupDetails
        //            on permissionGroup.GroupID equals groupDetail.GroupID
        //        where userGroup.UserId == userId
        //              && permissionGroup.IsActive
        //        select groupDetail.PermissionKey
        //    ).ToListAsync();

        //    // 4. Combine direct and group permissions
        //    var effectivePermissions = directPermissions
        //        .Union(groupPermissions, StringComparer.OrdinalIgnoreCase)
        //        .Distinct(StringComparer.OrdinalIgnoreCase)
        //        .ToList();

        //    // 5. Save effective permissions in Redis
        //    await _cacheService.SetAsync(cacheKey, effectivePermissions);

        //    // 6. Return effective permissions
        //    return Result<List<string>>.Succeed(effectivePermissions);
        //}


        public async Task<Result<List<string>>> GetUserPermissionsAsync(string userId)
        {
            var roles = await _roleProvider.GetRolesAsync(userId);
            return await GetUserPermissionsAsync(userId, roles);
        }

        public async Task<Result<List<string>>> GetUserPermissionsAsync(string userId, IEnumerable<string>? roles)
        {
            var own = await GetOwnPermissionsAsync(userId);
            var fromRoles = await GetRoleDefaultPermissionsAsync(roles);

            var effective = own
                .Union(fromRoles, StringComparer.OrdinalIgnoreCase)
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToList();

            return Result<List<string>>.Succeed(effective);
        }

        // The user's own part: direct permissions + assigned active groups (cached, exactly as before)
        private async Task<List<string>> GetOwnPermissionsAsync(string userId)
        {
            string cacheKey = $"permission:{userId}";

            var cached = await _cacheService.GetAsync<List<string>>(cacheKey);

            if (cached != null)
            {
                return cached;
            }

            var directPermissions = await _context.utblAppUserPermissions
                .Where(x => x.UserId == userId)
                .Select(x => x.PermissionKey)
                .ToListAsync();

            var groupPermissions = await (
                from userGroup in _context.utblAppUserPermissionGroups
                join permissionGroup in _context.utblAppPermissionGroups
                    on userGroup.GroupID equals permissionGroup.GroupID
                join groupDetail in _context.utblAppPermissionGroupDetails
                    on permissionGroup.GroupID equals groupDetail.GroupID
                where userGroup.UserId == userId
                      && permissionGroup.IsActive
                select groupDetail.PermissionKey
            ).ToListAsync();

            var own = directPermissions
                .Union(groupPermissions, StringComparer.OrdinalIgnoreCase)
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToList();

            await _cacheService.SetAsync(cacheKey, own);

            return own;
        }

        // The role part: the permission keys of every default group of the user's roles.
        // Cached per ROLE (not per user), so a role change in the token applies at once.
        private async Task<List<string>> GetRoleDefaultPermissionsAsync(IEnumerable<string>? roles)
        {
            var result = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            if (roles == null) return result.ToList();

            var roleList = roles
                .Where(r => !string.IsNullOrWhiteSpace(r))
                .Select(r => r.Trim())
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToList();

            foreach (var role in roleList)
            {
                var cacheKey = RoleCacheKey(role);
                var keys = await _cacheService.GetAsync<List<string>>(cacheKey);

                if (keys == null)
                {
                    keys = await (
                        from roleDefault in _context.utblAppRoleDefaultGroups
                        join permissionGroup in _context.utblAppPermissionGroups
                            on roleDefault.GroupID equals permissionGroup.GroupID
                        join groupDetail in _context.utblAppPermissionGroupDetails
                            on permissionGroup.GroupID equals groupDetail.GroupID
                        where roleDefault.RoleName == role
                              && permissionGroup.IsActive
                        select groupDetail.PermissionKey
                    ).Distinct().ToListAsync();

                    await _cacheService.SetAsync(cacheKey, keys);
                }

                result.UnionWith(keys);
            }

            return result.ToList();
        }

        private static string RoleCacheKey(string role) => $"role-permissions:{role.Trim().ToLowerInvariant()}";

        // Clears the cached permissions of every role that has defaults (plus one extra role if given)
        private async Task InvalidateRoleCachesAsync(string? extraRole = null)
        {
            var roles = await _context.utblAppRoleDefaultGroups
                .Select(x => x.RoleName)
                .Distinct()
                .ToListAsync();

            if (!string.IsNullOrWhiteSpace(extraRole))
            {
                roles.Add(extraRole);
            }

            foreach (var role in roles.Distinct(StringComparer.OrdinalIgnoreCase))
            {
                await _cacheService.RemoveAsync(RoleCacheKey(role));
            }
        }

        public async Task<Result> RevokePermissionsFromUserAsync(string userId, List<string> permissionKeys)
        {
            var permissions = new List<utblAppUserPermission>();
            foreach (var permissionKey in permissionKeys)
            {
                var permission = await _context.utblAppUserPermissions
                .Where(up => up.UserId == userId && up.PermissionKey == permissionKey)
                .FirstOrDefaultAsync();
                permissions.Add(permission!);
            }

            _context.utblAppUserPermissions.RemoveRange(permissions);
            await _context.SaveChangesAsync();

            // Invalidate cache
            await _cacheService.RemoveAsync($"permission:{userId}");

            return Result.Succeed("User permissions revoked");
        }
        public async Task<bool> HoldsAsync(string? userId, IEnumerable<string>? roles, string permissionKey)
        {
            var roleList = roles?.ToList() ?? new List<string>();
            if (roleList.Contains(ATOGRegistration.Application.Helpers.AppRoles.SuperAdmin, StringComparer.OrdinalIgnoreCase))
                return true;
            if (string.IsNullOrEmpty(userId))
                return false;

            var keys = await GetUserPermissionsAsync(userId, roleList);
            return keys.IsSuccess && keys.Data?.Contains(permissionKey, StringComparer.OrdinalIgnoreCase) == true;
        }

        public async Task<Result> HasPermissionAsync(string userId, string permissionSlug)
        {
            // Check direct permissions
            var hasDirectPermission = await _context.utblAppUserPermissions
                .AnyAsync(up => up.UserId == userId && up.PermissionKey == permissionSlug);

            if (hasDirectPermission)
                return Result.Succeed(); ;

            // Check group permissions
            //var hasGroupPermission = await _unitOfWork.UserPermissionGroups
            //    .Where(upg => upg.UserId == userId)
            //    .Include(upg => upg.Group)
            //    .Where(upg => upg.Group.IsActive)
            //    .SelectMany(upg => upg.Group.GroupPermissions)
            //    .AnyAsync(gp => gp.Permission.PermissionSlug == permissionSlug && gp.Permission.IsActive);

            return Result.Fail("Invalid");
        }


        #region Business-Friendly Permission Catalog

        public async Task<Result<IEnumerable<PermissionCatalogDto>>> GetPermissionCatalogAsync()
        {
            var result = await (
                from catalog in _context.utblAppPermissionCatalogs
                join permission in _context.utblAppPermissions
                    on catalog.PermissionKey equals permission.PermissionKey
                where catalog.IsActive
                select new PermissionCatalogDto
                {
                    PermissionCatalogID = catalog.PermissionCatalogID,
                    PermissionKey = catalog.PermissionKey,
                    ModuleName = catalog.ModuleName,
                    DisplayName = catalog.DisplayName,
                    BusinessDescription = catalog.BusinessDescription,
                    SortOrder = catalog.SortOrder
                }
            )
            .Distinct()
            .OrderBy(x => x.ModuleName)
            .ThenBy(x => x.SortOrder)
            .ToListAsync();

            return Result<IEnumerable<PermissionCatalogDto>>.Succeed(result);
        }


        public async Task<Result> SavePermissionCatalogAsync(PermissionCatalogUpdateDto dto)
        {
            var oldKey = dto.PermissionKey.Trim();
            var newKey = string.IsNullOrWhiteSpace(dto.NewPermissionKey) ? oldKey : dto.NewPermissionKey.Trim();
            dto.PermissionKey = oldKey;

            var permissionExists = await _context.utblAppPermissions
                .AnyAsync(x => x.PermissionKey == oldKey);

            if (!permissionExists)
            {
                return Result.Fail("Invalid PermissionKey. No endpoint permission exists.");
            }

            // Key changed (keys are case-insensitive, so a case-only change is ignored)
            if (!string.Equals(oldKey, newKey, StringComparison.OrdinalIgnoreCase))
            {
                var move = await MovePermissionKeyAsync(oldKey, newKey);

                if (!move.IsSuccess)
                {
                    return Result.Fail(move.Message ?? "Unable to change permission key.");
                }

                // Merged into a key that already exists: keep that key's name and description
                if (move.Data)
                {
                    return Result.Succeed(
                        $"Endpoints moved to the existing permission '{newKey}'. Its name and description were kept.");
                }

                // Plain rename: carry on with the normal catalog update on the new key
                dto.PermissionKey = newKey;
                dto.ModuleName = newKey.Split('.')[0];   // module follows the key prefix
            }

            var catalog = await _context.utblAppPermissionCatalogs
                .FirstOrDefaultAsync(x => x.PermissionKey == dto.PermissionKey);

            if (catalog == null)
            {
                catalog = new utblAppPermissionCatalog
                {
                    PermissionKey = dto.PermissionKey,
                    ModuleName = dto.ModuleName,
                    DisplayName = dto.DisplayName,
                    BusinessDescription = dto.BusinessDescription,
                    SortOrder = dto.SortOrder,
                    IsActive = dto.IsActive,
                    IsDisplayNameCustomized = false,
                    CreatedAt = DateTime.UtcNow
                };

                _context.utblAppPermissionCatalogs.Add(catalog);
            }
            else
            {
                catalog.DisplayName = dto.DisplayName;
                catalog.BusinessDescription = dto.BusinessDescription;
                catalog.ModuleName = dto.ModuleName;
                catalog.SortOrder = dto.SortOrder;
                catalog.IsActive = dto.IsActive;

                catalog.IsDisplayNameCustomized = true;
                catalog.UpdatedAt = DateTime.UtcNow;
            }

            await _context.SaveChangesAsync();

            await InvalidateAllPermissionCachesAsync();

            return Result.Succeed("Permission catalog saved successfully.");
        }

        // Moves endpoints, catalog row, group assignments and user assignments from oldKey to newKey.
        // Returns true in Data when newKey already had a catalog row (i.e. the keys were merged).
        private async Task<Result<bool>> MovePermissionKeyAsync(string oldKey, string newKey)
        {
            if (newKey.Length > 150 || !System.Text.RegularExpressions.Regex.IsMatch(newKey, @"^[A-Za-z0-9_.\-]+$"))
            {
                return Result<bool>.Fail(
                    "Permission key can only contain letters, numbers, dots, dashes and underscores (max 150).");
            }

            // look the target up first, so every step below uses the key's EXISTING spelling when merging
            var oldCatalog = await _context.utblAppPermissionCatalogs.FirstOrDefaultAsync(x => x.PermissionKey == oldKey);
            var targetCatalog = await _context.utblAppPermissionCatalogs.FirstOrDefaultAsync(x => x.PermissionKey == newKey);

            if (targetCatalog != null)
            {
                newKey = targetCatalog.PermissionKey;
            }

            var merged = targetCatalog != null;

            // 1) endpoints
            var endpoints = await _context.utblAppPermissions
                .Where(x => x.PermissionKey == oldKey)
                .ToListAsync();

            foreach (var endpoint in endpoints)
            {
                endpoint.PermissionKey = newKey;
            }

            // 2) catalog row
            if (oldCatalog != null)
            {
                if (merged)
                {
                    _context.utblAppPermissionCatalogs.Remove(oldCatalog);
                }
                else
                {
                    oldCatalog.PermissionKey = newKey;
                    oldCatalog.UpdatedAt = DateTime.UtcNow;
                }
            }

            // 3) groups that had the old key (skip groups that already have the new one)
            var groupsAlreadyOnNew = (await _context.utblAppPermissionGroupDetails
                    .Where(x => x.PermissionKey == newKey)
                    .Select(x => x.GroupID)
                    .ToListAsync())
                .ToHashSet();

            var oldGroupDetails = await _context.utblAppPermissionGroupDetails
                .Where(x => x.PermissionKey == oldKey)
                .ToListAsync();

            foreach (var detail in oldGroupDetails)
            {
                if (groupsAlreadyOnNew.Contains(detail.GroupID))
                    _context.utblAppPermissionGroupDetails.Remove(detail);
                else
                    detail.PermissionKey = newKey;
            }

            // 4) users that had the old key directly
            var usersAlreadyOnNew = (await _context.utblAppUserPermissions
                    .Where(x => x.PermissionKey == newKey)
                    .Select(x => x.UserId)
                    .ToListAsync())
                .ToHashSet();

            var oldUserPermissions = await _context.utblAppUserPermissions
                .Where(x => x.PermissionKey == oldKey)
                .ToListAsync();

            foreach (var userPermission in oldUserPermissions)
            {
                if (usersAlreadyOnNew.Contains(userPermission.UserId))
                    _context.utblAppUserPermissions.Remove(userPermission);
                else
                    userPermission.PermissionKey = newKey;
            }

            // 5) menu items that point at the old key
            var menuItems = await _context.utblAppMenuItems
                .Where(x => x.PermissionKey == oldKey)
                .ToListAsync();

            foreach (var menuItem in menuItems)
            {
                menuItem.PermissionKey = newKey;
            }

            await _context.SaveChangesAsync();          // the move itself is one atomic save
            await InvalidateAllPermissionCachesAsync();

            return Result<bool>.Succeed(merged);
        }
        #endregion

        #region Permission Group Management

        public async Task<Result<IEnumerable<PermissionGroupDto>>> GetPermissionGroupsAsync()
        {
            var groups = await _context.utblAppPermissionGroups
                .Select(g => new PermissionGroupDto
                {
                    GroupID = g.GroupID,
                    GroupName = g.GroupName,
                    Description = g.Description,
                    IsActive = g.IsActive,
                    PermissionCount = _context.utblAppPermissionGroupDetails
                        .Count(d => d.GroupID == g.GroupID)
                })
                .OrderBy(x => x.GroupName)
                .ToListAsync();

            return Result<IEnumerable<PermissionGroupDto>>.Succeed(groups);
        }


        public async Task<Result<PermissionGroupDto>> GetPermissionGroupByIDAsync(int groupId)
        {
            var group = await _context.utblAppPermissionGroups
                .Where(x => x.GroupID == groupId)
                .Select(g => new PermissionGroupDto
                {
                    GroupID = g.GroupID,
                    GroupName = g.GroupName,
                    Description = g.Description,
                    IsActive = g.IsActive,
                    PermissionCount = _context.utblAppPermissionGroupDetails
                        .Count(d => d.GroupID == g.GroupID)
                })
                .FirstOrDefaultAsync();

            if (group == null)
            {
                return Result<PermissionGroupDto>.Fail(
                    "Permission group not found.");
            }

            return Result<PermissionGroupDto>.Succeed(group);
        }


        public async Task<Result<PermissionGroupDto>> SavePermissionGroupAsync(PermissionGroupManageDto dto)
        {
            var groupName = dto.GroupName.Trim();

            var groupNameExists = await _context.utblAppPermissionGroups
                .AnyAsync(x => x.GroupName == groupName && x.GroupID != dto.GroupID);

            if (groupNameExists)
                return Result<PermissionGroupDto>.Fail("A permission group with this name already exists.");

            utblAppPermissionGroup group;

            if (dto.GroupID == 0)
            {
                group = new utblAppPermissionGroup
                {
                    GroupName = groupName,
                    Description = dto.Description,
                    IsActive = dto.IsActive,
                    CreatedBy = dto.ModifiedBy,
                    CreatedAt = DateTime.UtcNow
                };
                _context.utblAppPermissionGroups.Add(group);
            }
            else
            {
                group = await _context.utblAppPermissionGroups
                    .FirstOrDefaultAsync(x => x.GroupID == dto.GroupID);

                if (group == null)
                    return Result<PermissionGroupDto>.Fail("Permission group not found.");

                group.GroupName = groupName;
                group.Description = dto.Description;
                group.IsActive = dto.IsActive;
                group.UpdatedBy = dto.ModifiedBy;
                group.UpdatedAt = DateTime.UtcNow;
            }

            await _context.SaveChangesAsync();          // GroupID is populated here for new groups
            await InvalidateAllPermissionCachesAsync();

            var count = await _context.utblAppPermissionGroupDetails.CountAsync(d => d.GroupID == group.GroupID);

            return Result<PermissionGroupDto>.Succeed(new PermissionGroupDto
            {
                GroupID = group.GroupID,
                GroupName = group.GroupName,
                Description = group.Description,
                IsActive = group.IsActive,
                PermissionCount = count
            });
        }


        public async Task<Result> DeactivatePermissionGroupAsync(int groupId)
        {
            var group = await _context.utblAppPermissionGroups
                .FirstOrDefaultAsync(x => x.GroupID == groupId);

            if (group == null)
            {
                return Result.Fail("Permission group not found.");
            }

            group.IsActive = false;
            group.UpdatedAt = DateTime.UtcNow;

            await _context.SaveChangesAsync();

            await InvalidateGroupUserCachesAsync(groupId);

            return Result.Succeed("Permission group deactivated successfully.");
        }


        public async Task<Result<IEnumerable<PermissionCatalogDto>>> GetGroupPermissionsAsync(int groupId)
        {
            var groupExists = await _context.utblAppPermissionGroups
                .AnyAsync(x => x.GroupID == groupId);

            if (!groupExists)
            {
                return Result<IEnumerable<PermissionCatalogDto>>.Fail(
                    "Permission group not found.");
            }

            var permissions = await (
                from catalog in _context.utblAppPermissionCatalogs
                join detail in _context.utblAppPermissionGroupDetails
                    on catalog.PermissionKey equals detail.PermissionKey
                where detail.GroupID == groupId
                      && catalog.IsActive
                select new PermissionCatalogDto
                {
                    PermissionCatalogID = catalog.PermissionCatalogID,
                    PermissionKey = catalog.PermissionKey,
                    ModuleName = catalog.ModuleName,
                    DisplayName = catalog.DisplayName,
                    BusinessDescription = catalog.BusinessDescription,
                    SortOrder = catalog.SortOrder,
                    UserHasPermission = true
                }
            )
            .OrderBy(x => x.ModuleName)
            .ThenBy(x => x.SortOrder)
            .ToListAsync();

            return Result<IEnumerable<PermissionCatalogDto>>.Succeed(permissions);
        }


        public async Task<Result> AssignPermissionsToGroupAsync(PermissionGroupAssignDto dto)
        {
            var group = await _context.utblAppPermissionGroups
                .FirstOrDefaultAsync(x => x.GroupID == dto.GroupID);

            if (group == null)
            {
                return Result.Fail("Permission group not found.");
            }

            var selectedKeys = dto.PermissionKeys
                .Where(x => !string.IsNullOrWhiteSpace(x))
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToList();

            // Validate selected permission keys against active catalog
            var validKeys = await _context.utblAppPermissionCatalogs
                .Where(x => x.IsActive && selectedKeys.Contains(x.PermissionKey))
                .Select(x => x.PermissionKey)
                .ToListAsync();

            if (validKeys.Count != selectedKeys.Count)
            {
                return Result.Fail(
                    "One or more selected permissions are invalid or inactive.");
            }

            // Remove existing group permissions
            var existingDetails = await _context.utblAppPermissionGroupDetails
                .Where(x => x.GroupID == dto.GroupID)
                .ToListAsync();

            _context.utblAppPermissionGroupDetails.RemoveRange(existingDetails);

            // Add selected permissions
            var newDetails = selectedKeys.Select(permissionKey =>
                new utblAppPermissionGroupDetail
                {
                    GroupID = dto.GroupID,
                    PermissionKey = permissionKey,
                    CreatedAt = DateTime.UtcNow
                }).ToList();

            await _context.utblAppPermissionGroupDetails.AddRangeAsync(newDetails);

            await _context.SaveChangesAsync();

            // Invalidate caches of users assigned to this group
            await InvalidateGroupUserCachesAsync(dto.GroupID);

            return Result.Succeed("Group permissions updated successfully.");
        }

        #endregion

        #region User Permission Group Management

        public async Task<Result<IEnumerable<UserPermissionGroupDto>>> GetUserPermissionGroupsAsync(string userId)
        {
            var assignedGroupIds = await _context.utblAppUserPermissionGroups
                .Where(x => x.UserId == userId)
                .Select(x => x.GroupID)
                .ToListAsync();

            var groups = await _context.utblAppPermissionGroups
                .Where(x => x.IsActive)
                .Select(x => new UserPermissionGroupDto
                {
                    GroupID = x.GroupID,
                    GroupName = x.GroupName,
                    Description = x.Description,
                    UserHasGroup = assignedGroupIds.Contains(x.GroupID)
                })
                .OrderBy(x => x.GroupName)
                .ToListAsync();

            var keyLookup = (await _context.utblAppPermissionGroupDetails
                    .Select(d => new { d.GroupID, d.PermissionKey })
                    .ToListAsync())
                .GroupBy(d => d.GroupID)
                .ToDictionary(g => g.Key, g => g.Select(d => d.PermissionKey).ToList());

            foreach (var group in groups)
            {
                group.PermissionKeys = keyLookup.TryGetValue(group.GroupID, out var keys)
                    ? keys
                    : new List<string>();
            }

            var userRoles = await _roleProvider.GetRolesAsync(userId);

            var roleGroupRows = await _context.utblAppRoleDefaultGroups
                .Where(x => userRoles.Contains(x.RoleName))
                .ToListAsync();

            var rolesByGroup = roleGroupRows
                .GroupBy(x => x.GroupID)
                .ToDictionary(
                    g => g.Key,
                    g => g.Select(x => x.RoleName).Distinct().OrderBy(n => n).ToList());

            foreach (var group in groups)
            {
                group.ViaRoles = rolesByGroup.TryGetValue(group.GroupID, out var viaRoles)
                    ? viaRoles
                    : new List<string>();
            }

            return Result<IEnumerable<UserPermissionGroupDto>>.Succeed(groups);
        }

        public async Task<Result<UserPermissionSummaryDto>> GetUserPermissionSummaryAsync(string userId)
        {
            var direct = await _context.utblAppUserPermissions
                .Where(x => x.UserId == userId)
                .Select(x => x.PermissionKey)
                .ToListAsync();

            var viaGroups = await (
                from ug in _context.utblAppUserPermissionGroups
                join g in _context.utblAppPermissionGroups on ug.GroupID equals g.GroupID
                join d in _context.utblAppPermissionGroupDetails on g.GroupID equals d.GroupID
                where ug.UserId == userId && g.IsActive
                select new UserGroupKeyDto { PermissionKey = d.PermissionKey, GroupName = g.GroupName }
            ).ToListAsync();

            return Result<UserPermissionSummaryDto>.Succeed(new UserPermissionSummaryDto
            {
                DirectKeys = direct,
                GroupKeys = viaGroups
            });
        }

        public async Task<Result> AssignUserAccessAsync(UserAccessAssignDto dto)
        {
            var userResult = await _accountService.GetUserByIDAsync(dto.UserId);

            if (!userResult.IsSuccess || userResult.Data == null)
                return Result.Fail(userResult.Message ?? "User not found.");

            var groupIds = dto.GroupIDs.Distinct().ToList();

            var permissionKeys = dto.PermissionKeys
                .Where(x => !string.IsNullOrWhiteSpace(x))
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToList();

            // Validate groups
            var activeGroupIds = await _context.utblAppPermissionGroups
                .Where(x => x.IsActive)
                .Select(x => x.GroupID)
                .ToListAsync();

            if (groupIds.Any(id => !activeGroupIds.Contains(id)))
                return Result.Fail("One or more selected groups are invalid or inactive.");

            // Validate keys
            var validKeys = await _context.utblAppPermissions
                .Where(x => permissionKeys.Contains(x.PermissionKey))
                .Select(x => x.PermissionKey)
                .Distinct()
                .ToListAsync();

            if (validKeys.Count != permissionKeys.Count)
                return Result.Fail("One or more selected permissions are invalid.");

            // Replace direct permissions
            var existingDirect = await _context.utblAppUserPermissions
                .Where(x => x.UserId == dto.UserId)
                .ToListAsync();
            _context.utblAppUserPermissions.RemoveRange(existingDirect);

            // Replace assignments to ACTIVE groups only, so a user keeps a deactivated
            // group if it is reactivated later
            var existingGroups = await _context.utblAppUserPermissionGroups
                .Where(x => x.UserId == dto.UserId && activeGroupIds.Contains(x.GroupID))
                .ToListAsync();
            _context.utblAppUserPermissionGroups.RemoveRange(existingGroups);

            var now = DateTime.UtcNow;

            _context.utblAppUserPermissions.AddRange(permissionKeys.Select(key =>
                new utblAppUserPermission
                {
                    UserId = dto.UserId,
                    PermissionKey = key,
                    GrantedBy = dto.GrantedBy!,
                    GrantedAt = now
                }));

            _context.utblAppUserPermissionGroups.AddRange(groupIds.Select(groupId =>
                new utblAppUserPermissionGroup
                {
                    UserId = dto.UserId,
                    GroupID = groupId,
                    GrantedBy = dto.GrantedBy,
                    GrantedAt = now
                }));

            await _context.SaveChangesAsync();   // one save, so it is all-or-nothing

            await _cacheService.RemoveAsync($"permission:{dto.UserId}");

            return Result.Succeed("User access updated successfully.");
        }
        #endregion

        #region Default Permissions

        public async Task<Result<List<RoleDefaultDto>>> GetRoleDefaultsAsync()
        {
            var knownRoles = await _roleProvider.GetAllRolesAsync();

            var mappings = await _context.utblAppRoleDefaultGroups
                .AsNoTracking()
                .ToListAsync();

            var groups = await _context.utblAppPermissionGroups
                .AsNoTracking()
                .ToDictionaryAsync(g => g.GroupID, g => new { g.GroupName, g.IsActive });

            // roles that exist, plus roles that have defaults but no longer exist (so they stay visible)
            var allRoles = knownRoles
                .Union(mappings.Select(m => m.RoleName), StringComparer.OrdinalIgnoreCase)
                .OrderBy(r => r)
                .ToList();

            var result = allRoles.Select(role =>
            {
                var roleMappings = mappings
                    .Where(m => string.Equals(m.RoleName, role, StringComparison.OrdinalIgnoreCase))
                    .ToList();

                return new RoleDefaultDto
                {
                    RoleName = role,
                    RoleExists = knownRoles.Contains(role, StringComparer.OrdinalIgnoreCase),
                    GroupIDs = roleMappings.Select(m => m.GroupID).ToList(),
                    GroupNames = roleMappings
                        .Where(m => groups.ContainsKey(m.GroupID))
                        .Select(m => groups[m.GroupID].GroupName + (groups[m.GroupID].IsActive ? "" : " (inactive)"))
                        .OrderBy(n => n)
                        .ToList()
                };
            }).ToList();

            return Result<List<RoleDefaultDto>>.Succeed(result);
        }

        public async Task<Result> SaveRoleDefaultsAsync(RoleDefaultSaveDto dto)
        {
            var role = dto.RoleName?.Trim();

            if (string.IsNullOrWhiteSpace(role))
            {
                return Result.Fail("Role name is required.");
            }

            var groupIds = dto.GroupIDs.Distinct().ToList();

            var validIds = await _context.utblAppPermissionGroups
                .Where(x => x.IsActive && groupIds.Contains(x.GroupID))
                .Select(x => x.GroupID)
                .ToListAsync();

            if (validIds.Count != groupIds.Count)
            {
                return Result.Fail("One or more selected groups are invalid or inactive.");
            }

            var existing = await _context.utblAppRoleDefaultGroups
                .Where(x => x.RoleName == role)
                .ToListAsync();

            _context.utblAppRoleDefaultGroups.RemoveRange(existing);

            _context.utblAppRoleDefaultGroups.AddRange(groupIds.Select(groupId =>
                new utblAppRoleDefaultGroup
                {
                    RoleName = role,
                    GroupID = groupId,
                    CreatedAt = DateTime.UtcNow,
                    CreatedBy = dto.ModifiedBy
                }));

            await _context.SaveChangesAsync();

            // the role may have just lost its last group, so clear it explicitly as well
            await InvalidateRoleCachesAsync(role);

            return Result.Succeed("Role defaults saved successfully.");
        }

        #endregion

        #region Helpers
        private async Task InvalidateGroupUserCachesAsync(int groupId)
        {
            var userIds = await _context.utblAppUserPermissionGroups
                .Where(x => x.GroupID == groupId)
                .Select(x => x.UserId)
                .Distinct()
                .ToListAsync();

            foreach (var userId in userIds)
            {
                await _cacheService.RemoveAsync($"permission:{userId}");
            }

            await InvalidateRoleCachesAsync();
        }

        private async Task InvalidateAllPermissionCachesAsync()
        {
            var directUserIds = await _context.utblAppUserPermissions
                .Select(x => x.UserId)
                .Distinct()
                .ToListAsync();

            var groupUserIds = await _context.utblAppUserPermissionGroups
                .Select(x => x.UserId)
                .Distinct()
                .ToListAsync();

            var userIds = directUserIds
                .Union(groupUserIds)
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToList();

            foreach (var userId in userIds)
            {
                await _cacheService.RemoveAsync($"permission:{userId}");
            }

            await InvalidateRoleCachesAsync();
        }
        #endregion
    }
}
