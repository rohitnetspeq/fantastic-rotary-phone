using Microsoft.EntityFrameworkCore;
using ATOGRegistration.Application.DTOs.PermissionMatrix;
using ATOGRegistration.Application.Helpers;
using ATOGRegistration.Application.Interfaces;
using ATOGRegistration.Application.Interfaces.Permission;
using ATOGRegistration.Domain.Entities.Permission;
using ATOGRegistration.Infrastructure.Data;
using ATOGRegistration.Shared.Models;
using System.Security.Claims;

namespace ATOGRegistration.Infrastructure.Services
{
    public class MenuService : IMenuService
    {
        private const string SuperAdminRole = "ATOGRegistration SuperAdmin";

        private readonly ApplicationDbContext _context;
        private readonly IPermissionService _permissionService;

        public MenuService(ApplicationDbContext context, IPermissionService permissionService)
        {
            _context = context;
            _permissionService = permissionService;
        }

        // =====================================================================
        // The menu a signed-in user sees
        // =====================================================================

        public async Task<Result<List<MenuItemDto>>> GetUserMenuAsync(string context, ClaimsPrincipal user)
        {
            var rows = await _context.utblAppMenuItems
                .AsNoTracking()
                .Where(x => x.Context == context && x.IsActive)
                .OrderBy(x => x.SortOrder)
                .ThenBy(x => x.Title)
                .ToListAsync();

            var isSuperAdmin = user.IsInRole(SuperAdminRole);
            var keys = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            if (!isSuperAdmin)
            {
                var userId = user.FindFirst(ClaimTypes.NameIdentifier)?.Value
                             ?? user.FindFirst("sub")?.Value;

                if (!string.IsNullOrEmpty(userId))
                {
                    var permissions = await _permissionService.GetUserPermissionsAsync(userId, UserRoleClaims.GetRoles(user));
                    if (permissions.IsSuccess && permissions.Data != null)
                    {
                        keys.UnionWith(permissions.Data);
                    }
                }
            }

            bool Allowed(utblAppMenuItem row)
            {
                if (isSuperAdmin) return true;

                var hasKey = !string.IsNullOrWhiteSpace(row.PermissionKey);
                var roles = SplitRoles(row.FallbackRoles);

                // nothing required: every signed-in user sees it
                if (!hasKey && roles.Length == 0) return true;

                if (hasKey && keys.Contains(row.PermissionKey!.Trim())) return true;

                return roles.Any(user.IsInRole);
            }

            static bool HasTarget(utblAppMenuItem row) =>
                !string.IsNullOrWhiteSpace(row.ComponentName) || !string.IsNullOrWhiteSpace(row.Url);

            var childrenByParent = rows
                .Where(r => r.ParentMenuItemID.HasValue)
                .GroupBy(r => r.ParentMenuItemID!.Value)
                .ToDictionary(g => g.Key, g => g.ToList());

            var menu = new List<MenuItemDto>();

            foreach (var top in rows.Where(r => r.ParentMenuItemID == null))
            {
                if (childrenByParent.TryGetValue(top.MenuItemID, out var children))
                {
                    // A group: shown only if at least one child is visible
                    var visible = children
                        .Where(c => Allowed(c) && HasTarget(c))
                        .Select(ToDto)
                        .ToList();

                    if (visible.Count == 0) continue;

                    var group = ToDto(top);
                    group.Children = visible;
                    menu.Add(group);
                }
                else if (Allowed(top) && HasTarget(top))
                {
                    menu.Add(ToDto(top));
                }
            }

            return Result<List<MenuItemDto>>.Succeed(menu);
        }

        // =====================================================================
        // ATOGRegistration SuperAdmin: list
        // =====================================================================

        public async Task<Result<List<MenuItemAdminDto>>> GetMenuItemsAsync(string context)
        {
            var rows = await _context.utblAppMenuItems
                .AsNoTracking()
                .Where(x => x.Context == context)
                .OrderBy(x => x.SortOrder)
                .ThenBy(x => x.Title)
                .ToListAsync();

            var existingKeys = (await _context.utblAppPermissions
                    .Select(p => p.PermissionKey)
                    .Distinct()
                    .ToListAsync())
                .ToHashSet(StringComparer.OrdinalIgnoreCase);

            var titles = rows.ToDictionary(r => r.MenuItemID, r => r.Title);

            // parents first, each followed by its children
            var ordered = new List<utblAppMenuItem>();

            foreach (var top in rows.Where(r => r.ParentMenuItemID == null))
            {
                ordered.Add(top);
                ordered.AddRange(rows.Where(r => r.ParentMenuItemID == top.MenuItemID));
            }

            // children whose parent is missing (so they are not lost from the list)
            ordered.AddRange(rows.Where(r =>
                r.ParentMenuItemID.HasValue && !titles.ContainsKey(r.ParentMenuItemID.Value)));

            var result = ordered.Select(r => new MenuItemAdminDto
            {
                MenuItemID = r.MenuItemID,
                Context = r.Context,
                ParentMenuItemID = r.ParentMenuItemID,
                ParentTitle = r.ParentMenuItemID.HasValue && titles.TryGetValue(r.ParentMenuItemID.Value, out var t) ? t : null,
                Title = r.Title,
                Icon = r.Icon,
                Url = r.Url,
                ComponentName = r.ComponentName,
                PermissionKey = r.PermissionKey,
                FallbackRoles = r.FallbackRoles,
                SortOrder = r.SortOrder,
                IsActive = r.IsActive,
                PermissionKeyMissing = !string.IsNullOrWhiteSpace(r.PermissionKey)
                                       && !existingKeys.Contains(r.PermissionKey)
            }).ToList();

            return Result<List<MenuItemAdminDto>>.Succeed(result);
        }

        // =====================================================================
        // ATOGRegistration SuperAdmin: create / update
        // =====================================================================

        public async Task<Result> SaveMenuItemAsync(MenuItemAdminDto dto)
        {
            var title = Clean(dto.Title);
            if (title == null) return Result.Fail("Title is required.");

            var context = MenuContexts.All.FirstOrDefault(c =>
                c.Equals(dto.Context?.Trim(), StringComparison.OrdinalIgnoreCase));
            if (context == null) return Result.Fail("Unknown menu context.");

            var url = Clean(dto.Url);

            if (url != null &&
                (!url.StartsWith('/') || url.StartsWith("//") || url.Contains(' ') || url.Contains('\\')))
            {
                return Result.Fail(
                    "The URL must be a page in this application, starting with a single '/', for example /Permission/Groups.");
            }

            var permissionKey = Clean(dto.PermissionKey);

            if (permissionKey != null)
            {
                var keyExists = await _context.utblAppPermissions.AnyAsync(p => p.PermissionKey == permissionKey);
                if (!keyExists) return Result.Fail("The selected permission key does not exist.");
            }

            var isNew = dto.MenuItemID == 0;
            utblAppMenuItem? row = null;

            if (!isNew)
            {
                row = await _context.utblAppMenuItems.FirstOrDefaultAsync(x => x.MenuItemID == dto.MenuItemID);
                if (row == null) return Result.Fail("Menu item not found.");
            }

            var hasChildren = !isNew &&
                await _context.utblAppMenuItems.AnyAsync(x => x.ParentMenuItemID == dto.MenuItemID);

            if (dto.ParentMenuItemID.HasValue)
            {
                if (dto.ParentMenuItemID == dto.MenuItemID)
                    return Result.Fail("An item cannot be its own parent.");

                var parent = await _context.utblAppMenuItems
                    .FirstOrDefaultAsync(x => x.MenuItemID == dto.ParentMenuItemID.Value);

                if (parent == null || !parent.Context.Equals(context, StringComparison.OrdinalIgnoreCase))
                    return Result.Fail("The parent item must exist in the same menu.");

                if (parent.ParentMenuItemID != null)
                    return Result.Fail("Only two levels are supported: a sub-item cannot be a parent.");

                if (hasChildren)
                    return Result.Fail("This item has sub-items, so it cannot become a sub-item itself.");
            }

            if (row != null && hasChildren &&
                !row.Context.Equals(context, StringComparison.OrdinalIgnoreCase))
            {
                return Result.Fail("Move or delete this item's sub-items before changing its menu.");
            }

            if (row == null)
            {
                row = new utblAppMenuItem { CreatedAt = DateTime.UtcNow };
                _context.utblAppMenuItems.Add(row);
            }
            else
            {
                row.UpdatedAt = DateTime.UtcNow;
            }

            row.Context = context;
            row.ParentMenuItemID = dto.ParentMenuItemID;
            row.Title = title;
            row.Icon = Clean(dto.Icon) ?? "fa fa-circle";
            row.Url = url;
            row.Area = null;          // legacy columns are no longer used
            row.Controller = null;
            row.Action = null;
            row.ComponentName = Clean(dto.ComponentName);
            row.PermissionKey = permissionKey;
            row.FallbackRoles = Clean(dto.FallbackRoles);
            row.SortOrder = dto.SortOrder;
            row.IsActive = dto.IsActive;

            await _context.SaveChangesAsync();

            return Result.Succeed("Menu item saved successfully.");
        }

        // =====================================================================
        // ATOGRegistration SuperAdmin: delete
        // =====================================================================

        public async Task<Result> DeleteMenuItemAsync(int menuItemId)
        {
            var row = await _context.utblAppMenuItems.FirstOrDefaultAsync(x => x.MenuItemID == menuItemId);
            if (row == null) return Result.Fail("Menu item not found.");

            var hasChildren = await _context.utblAppMenuItems.AnyAsync(x => x.ParentMenuItemID == menuItemId);
            if (hasChildren) return Result.Fail("This item has sub-items. Delete or move them first.");

            _context.utblAppMenuItems.Remove(row);
            await _context.SaveChangesAsync();

            return Result.Succeed("Menu item deleted.");
        }

        // =====================================================================
        // helpers
        // =====================================================================

        private static MenuItemDto ToDto(utblAppMenuItem r) => new()
        {
            Id = r.MenuItemID,
            Title = r.Title,
            Icon = r.Icon,
            Url = r.Url,
            ComponentName = r.ComponentName
        };

        private static string? Clean(string? value) =>
            string.IsNullOrWhiteSpace(value) ? null : value.Trim();

        private static string[] SplitRoles(string? roles) =>
            string.IsNullOrWhiteSpace(roles)
                ? Array.Empty<string>()
                : roles.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
    }
}