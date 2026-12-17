using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using ATOGRegistration.Domain.Entities.Permission;
using ATOGRegistration.Infrastructure.Permissions;
using ATOGRegistration.Infrastructure.Services;

namespace ATOGRegistration.Infrastructure.Data.Permission
{
    public static class SeedPermissions
    {
        public static async Task InitializeAsync(IServiceProvider serviceProvider)
        {
            using var scope = serviceProvider.CreateScope();

            var discoveryService = scope.ServiceProvider
                .GetRequiredService<EndpointDiscoveryService>();

            var dbContext = scope.ServiceProvider
                .GetRequiredService<ApplicationDbContext>();

            var availableEndpoints = discoveryService.GetAllEndpoints();

            // route -> display name from [PermissionDisplay] / action name
            var routeDisplay = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

            // STEP 1: Seed endpoint permissions (the DB key always wins once a row exists)
            var existingPermissions = await dbContext.utblAppPermissions.ToListAsync();

            var byRoute = new Dictionary<string, utblAppPermission>(StringComparer.OrdinalIgnoreCase);
            foreach (var p in existingPermissions)
            {
                if (!string.IsNullOrEmpty(p.RoutePath))
                    byRoute.TryAdd(p.RoutePath, p);
            }

            foreach (var ep in availableEndpoints)
            {
                var routePath = "/" + ep.RoutePattern.TrimStart('/');
                var description = $"Access to {ep.Area ?? "NA"} -> {ep.Controller} -> {ep.Action}";

                routeDisplay.TryAdd(routePath, ep.DisplayName);

                if (!byRoute.TryGetValue(routePath, out var current) &&
                    !byRoute.TryGetValue(ep.RoutePattern, out current))
                {
                    current = new utblAppPermission
                    {
                        PermissionKey = ep.DefaultPermissionKey,
                        Description = description,
                        Category = ep.Controller,
                        RoutePath = routePath
                    };

                    dbContext.utblAppPermissions.Add(current);
                }
                else
                {
                    current.Description = description;
                    current.Category = ep.Controller;
                    current.RoutePath = routePath;   // keep route format consistent
                }

                byRoute[routePath] = current;        // later verbs on the same route reuse it
            }

            // Keys code checks without an endpoint (Applications.ViewAll ...): a row without a route each
            foreach (var (key, name) in PlatformPermissionKeys.WithoutEndpoint)
            {
                if (existingPermissions.Any(p => p.RoutePath == null && string.Equals(p.PermissionKey, key, StringComparison.OrdinalIgnoreCase)))
                    continue;
                dbContext.utblAppPermissions.Add(new utblAppPermission
                {
                    PermissionKey = key,
                    Description = $"{name} (no endpoint: checked in code)",
                    Category = key.Split('.')[0],
                    RoutePath = null
                });
            }

            await dbContext.SaveChangesAsync();

            // STEP 2: Seed catalog from the keys that are actually stored in utblAppPermissions
            var storedRows = await dbContext.utblAppPermissions
                .AsNoTracking()
                .Select(p => new { p.PermissionKey, p.RoutePath })
                .ToListAsync();

            var keyGroups = storedRows
                .Where(x => !string.IsNullOrWhiteSpace(x.PermissionKey))
                .GroupBy(x => x.PermissionKey, StringComparer.OrdinalIgnoreCase)
                .ToList();

            var existingCatalog = await dbContext.utblAppPermissionCatalogs.ToListAsync();

            var catalogLookup = existingCatalog.ToDictionary(
                x => x.PermissionKey,
                StringComparer.OrdinalIgnoreCase);

            foreach (var group in keyGroups)
            {
                var key = group.Key;
                var moduleName = key.Split('.')[0];

                // 1) explicit default for shared keys, 2) display name of the first endpoint on this key,
                // 3) last segment of the key
                //string displayName;
                //if (!PermissionKeyDefaults.DisplayNames.TryGetValue(key, out displayName!))
                //{
                //    displayName = group
                //        .Select(r => r.RoutePath != null && routeDisplay.TryGetValue(r.RoutePath, out var d) ? d : null)
                //        .FirstOrDefault(d => !string.IsNullOrWhiteSpace(d))
                //        ?? key.Split('.').Last();
                //}

                var displayName = PlatformPermissionKeys.DisplayNames.GetValueOrDefault(key)
                ?? group
                .Select(r => r.RoutePath != null && routeDisplay.TryGetValue(r.RoutePath, out var d) ? d : null)
                .FirstOrDefault(d => !string.IsNullOrWhiteSpace(d))
                ?? key.Split('.').Last();

                if (catalogLookup.TryGetValue(key, out var catalogItem))
                {
                    // Super Admin edits are never overwritten
                    if (!catalogItem.IsDisplayNameCustomized)
                    {
                        catalogItem.ModuleName = moduleName;
                        catalogItem.DisplayName = displayName;
                        catalogItem.UpdatedAt = DateTime.UtcNow;
                    }
                }
                else
                {
                    var created = new utblAppPermissionCatalog
                    {
                        PermissionKey = key,
                        ModuleName = moduleName,
                        DisplayName = displayName,
                        BusinessDescription = string.Empty,
                        SortOrder = 0,
                        IsActive = true,
                        IsDisplayNameCustomized = false,
                        CreatedAt = DateTime.UtcNow,
                        UpdatedAt = null
                    };

                    dbContext.utblAppPermissionCatalogs.Add(created);
                    catalogLookup.Add(key, created);
                }
            }

            await dbContext.SaveChangesAsync();
        }
    }
}