using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using ATOGRegistration.DynamicDashboard.Contracts;
using ATOGRegistration.DynamicDashboard.Contracts.DTOs;
using ATOGRegistration.DynamicDashboard.Contracts.DTOs.DrillDown;
using ATOGRegistration.DynamicDashboard.Contracts.DTOs.Filters;
using ATOGRegistration.DynamicDashboard.Contracts.Response;
using ATOGRegistration.DynamicDashboard.Contracts.ViewModels.Dashboard;
using ATOGRegistration.DynamicDashboard.Contracts.ViewModels.Widget;
using ATOGRegistration.DynamicDashboard.Data;
using ATOGRegistration.DynamicDashboard.Data.Entities;
using ATOGRegistration.DynamicDashboard.Data.Enums;
using ATOGRegistration.DynamicDashboard.Services.Interfaces;
using System.Text.Json;

namespace ATOGRegistration.DynamicDashboard.Services
{
    internal class DashboardService : IDashboardService
    {
        private readonly DynamicDashboardDbContext _context;
        private readonly ILogger<DashboardService> _logger;

        private readonly DrillDownConfigurationValidator
            _drillDownValidator;

        private readonly DrillDownResolver
            _drillDownResolver;
        private readonly DashboardFilterConfigurationValidator _dashboardFilterValidator;

        public DashboardService(
    DynamicDashboardDbContext context,
    ILogger<DashboardService> logger,
    DrillDownConfigurationValidator drillDownValidator,
    DrillDownResolver drillDownResolver,
    DashboardFilterConfigurationValidator dashboardFilterValidator)
        {
            _context = context;
            _logger = logger;
            _drillDownValidator = drillDownValidator;
            _drillDownResolver = drillDownResolver;
            _dashboardFilterValidator = dashboardFilterValidator;
        }

        public async Task<PaginatedResult<DashboardViewModel>> GetPagedAsync(FilterQuery filter, CancellationToken cancellationToken = default)
        {
            try
            {
                var page = Math.Max(filter.PageNo, 1);
                var pageSize = Math.Clamp(filter.PageSize, 1, 100);

                var query = _context.Dashboards
                    .AsNoTracking();

                if (!string.IsNullOrWhiteSpace(filter.SearchTerm))
                {
                    var searchTerm = filter.SearchTerm.Trim();

                    query = query.Where(x =>
                        x.DashboardName.Contains(searchTerm) ||
                        x.DisplayName.Contains(searchTerm));
                }

                var total = await query.CountAsync(cancellationToken);

                var dashboards = await query
                    .OrderBy(x => x.DashboardName)
                    .ThenBy(x => x.DashboardID)
                    .Skip((page - 1) * pageSize)
                    .Take(pageSize)
                    .Select(x => new DashboardViewModel
                    {
                        DashboardID = x.DashboardID,
                        DashboardName = x.DashboardName,
                        DisplayName = x.DisplayName,
                        Description = x.Description ?? string.Empty,
                        IsActive = x.IsActive,

                        Roles = x.Roles
                            .Select(r => r.Role)
                            .ToList()
                    })
                    .ToListAsync(cancellationToken);

                return PaginatedResult<DashboardViewModel>.Create(dashboards, total, page, pageSize);
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Failed to retrieve paginated dashboards.");
                return PaginatedResult<DashboardViewModel>.Fail("Failed to get dashboards.");
            }
        }

        public async Task<Result<DashboardViewModel>> GetAsync(long id, CancellationToken cancellationToken = default)
        {
            try
            {
                var dashboard = await _context.Dashboards
                    .AsNoTracking()
                    .Where(x => x.DashboardID == id)
                    .Select(x => new DashboardViewModel
                    {
                        DashboardID = x.DashboardID,
                        DashboardName = x.DashboardName,
                        DisplayName = x.DisplayName,
                        Description = x.Description ?? string.Empty,
                        IsActive = x.IsActive,

                        Roles = x.Roles
                            .Select(r => r.Role)
                            .ToList()
                    })
                    .FirstOrDefaultAsync(cancellationToken);

                if (dashboard is null)
                    return Result<DashboardViewModel>.Fail("Dashboard not found.");

                return Result<DashboardViewModel>.Succeed(dashboard);
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Failed to retrieve dashboard with ID {DashboardID}.", id);

                return Result<DashboardViewModel>.Fail("Failed to retrieve dashboard.");
            }
        }

        public async Task<Result> SaveAsync(DashboardViewModel model, string userId, CancellationToken cancellationToken = default)
        {
            try
            {
                if (model is null)
                    return Result.Fail("Invalid dashboard.");

                if (string.IsNullOrWhiteSpace(model.DashboardName))
                    return Result.Fail("Dashboard name is required.");

                if (string.IsNullOrWhiteSpace(model.DisplayName))
                    return Result.Fail("Display name is required.");

                var dashboardName = model.DashboardName.Trim();
                var displayName = model.DisplayName.Trim();

                var dashboardId = model.DashboardID ?? 0;
                var isNew = dashboardId == 0;

                // Check for duplicate dashboard name.
                var duplicateExists = await _context.Dashboards
                    .AnyAsync(
                        x => x.DashboardName == dashboardName &&
                             x.DashboardID != dashboardId,
                        cancellationToken);

                if (duplicateExists)
                    return Result.Fail("A dashboard with this name already exists.");

                // Normalize and remove duplicate role names.
                var roles = (model.Roles ?? [])
                    .Where(x => !string.IsNullOrWhiteSpace(x))
                    .Select(x => x.Trim())
                    .Distinct(StringComparer.OrdinalIgnoreCase)
                    .ToList();

                await using var transaction = await _context.Database.BeginTransactionAsync(cancellationToken);

                Dashboard? dashboard;

                if (isNew)
                {
                    dashboard = new Dashboard
                    {
                        DashboardName = dashboardName,
                        DisplayName = displayName,
                        Description = model.Description?.Trim(),
                        IsActive = model.IsActive,
                        TransDate = DateTime.UtcNow,
                        LastUpdatedBy = userId
                    };
                    foreach (var role in roles)
                    {
                        dashboard.Roles.Add(new DashboardRole
                        {
                            Role = role,
                            Dashboard = dashboard
                        });
                    }

                    _context.Dashboards.Add(dashboard);
                }
                else
                {
                    dashboard = await _context.Dashboards
                        .Include(x => x.Roles)
                        .FirstOrDefaultAsync(
                            x => x.DashboardID == dashboardId,
                            cancellationToken);

                    if (dashboard is null)
                        return Result.Fail("Dashboard not found.");

                    dashboard.DashboardName = dashboardName;
                    dashboard.DisplayName = displayName;
                    dashboard.Description = model.Description?.Trim();
                    dashboard.IsActive = model.IsActive;
                    dashboard.LastUpdatedBy = userId;

                    // Remove roles that are no longer assigned.
                    var rolesToRemove = dashboard.Roles
                        .Where(x => !roles.Contains(
                            x.Role,
                            StringComparer.OrdinalIgnoreCase))
                        .ToList();

                    _context.Set<DashboardRole>().RemoveRange(rolesToRemove);

                    // Add newly assigned roles.
                    var existingRoles = dashboard.Roles
                        .Select(x => x.Role)
                        .ToHashSet(StringComparer.OrdinalIgnoreCase);

                    foreach (var role in roles.Where(x => !existingRoles.Contains(x)))
                    {
                        dashboard.Roles.Add(new DashboardRole
                        {
                            Role = role,
                            Dashboard = dashboard
                        });
                    }
                }

                await _context.SaveChangesAsync(cancellationToken);
                await transaction.CommitAsync(cancellationToken);

                return Result.Succeed(
                    isNew
                        ? "Dashboard created successfully."
                        : "Dashboard updated successfully.");
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch (DbUpdateException ex)
            {
                _logger.LogError(ex, "Database error while saving dashboard.");
                return Result.Fail("Failed to save dashboard. Check for duplicate dashboard names.");
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Failed to save dashboard.");
                return Result.Fail("Failed to save dashboard.");
            }
        }

        public async Task<Result<DashboardManageViewModel>> GetManageAsync(long id, string? userId, CancellationToken cancellationToken = default)
        {
            try
            {
                var dashboard = await _context.Dashboards
                    .AsNoTracking()
                    .Where(x => x.DashboardID == id)
                    .Select(x => new
                    {
                        x.DashboardID,
                        x.DashboardName,
                        x.DisplayName,
                        x.Description,
                        x.FilterConfig,
                        Widgets = x.Widgets.Select(dw => new
                        {
                            dw.DashboardWidgetID,
                            dw.WidgetID,
                            dw.Widget.WidgetName,
                            dw.Widget.WidgetType,
                            DataProviderKey = dw.Widget.DataProvider.DataProviderKey,
                            DefaultConfig = dw.OverrideConfig ?? dw.Widget.DefaultConfig,

                            Placement = dw.Placements
                                .Where(p =>
                                    p.ScopeType == WidgetPlacementScope.GLOBAL ||
                                    (userId != null &&
                                     p.ScopeType == WidgetPlacementScope.USER &&
                                     p.UserID == userId))
                                .OrderBy(p =>
                                    p.ScopeType == WidgetPlacementScope.USER ? 0 : 1)
                                .ThenBy(p => p.DashboardWidgetPlacementID)
                                .Select(p => new
                                {
                                    p.DashboardWidgetPlacementID,
                                    p.GridX,
                                    p.GridY,
                                    p.GridWidth,
                                    p.GridHeight
                                })
                                .FirstOrDefault()
                        })
                    })
                    .FirstOrDefaultAsync(cancellationToken);

                if (dashboard is null)
                    return Result<DashboardManageViewModel>.Fail("Dashboard not found.");

                var result = new DashboardManageViewModel
                {
                    DashboardID = dashboard.DashboardID,
                    DashboardName = dashboard.DashboardName,
                    DisplayName = dashboard.DisplayName,
                    Description = dashboard.Description,
                    FilterConfig = dashboard.FilterConfig,
                    Widgets = dashboard.Widgets.Select(w => new DashboardWidgetViewModel
                    {
                        DashboardWidgetID = w.DashboardWidgetID,
                        WidgetID = w.WidgetID,
                        WidgetName = w.WidgetName,
                        WidgetType = w.WidgetType,
                        DataProviderKey = w.DataProviderKey,
                        DefaultConfig = w.DefaultConfig,

                        DashboardWidgetPlacementID = w.Placement?.DashboardWidgetPlacementID,

                        GridX = w.Placement?.GridX ?? 0,
                        GridY = w.Placement?.GridY ?? 0,
                        GridWidth = w.Placement?.GridWidth ?? 4,
                        GridHeight = w.Placement?.GridHeight ?? 2
                    }).ToList()
                };

                return Result<DashboardManageViewModel>.Succeed(result);
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Failed to retrieve dashboard management details for DashboardID {DashboardID}.", id);
                return Result<DashboardManageViewModel>.Fail("Failed to retrieve dashboard details.");
            }
        }

        public async Task<Result> AddWidgetAsync(long dashboardId, long widgetId, CancellationToken cancellationToken = default)
        {
            try
            {
                var dashboardExists = await _context.Dashboards
                    .AnyAsync(
                        x => x.DashboardID == dashboardId,
                        cancellationToken);

                if (!dashboardExists)
                    return Result.Fail("Dashboard not found.");

                var widgetExists = await _context.Widgets
                    .AnyAsync(
                        x => x.WidgetID == widgetId && x.IsActive,
                        cancellationToken);

                if (!widgetExists)
                    return Result.Fail("Widget not found or inactive.");

                var dashboardWidget = new DashboardWidget
                {
                    DashboardID = dashboardId,
                    WidgetID = widgetId,
                    TransDate = DateTime.UtcNow,
                    Placements =
                    {
                        new DashboardWidgetPlacement
                        {
                            ScopeType = WidgetPlacementScope.GLOBAL,
                            GridX = 0,
                            GridY = 0,
                            GridWidth = 4,
                            GridHeight = 2,
                            TransDate = DateTime.UtcNow
                        }
                    }
                };

                _context.WidgetInstances.Add(dashboardWidget);

                await _context.SaveChangesAsync(cancellationToken);

                return Result.Succeed("Widget added to dashboard successfully.");
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch (DbUpdateException ex)
            {
                _logger.LogError(ex, "Database error while adding WidgetID {WidgetID} to DashboardID {DashboardID}.", widgetId, dashboardId);
                return Result.Fail("Failed to add widget to dashboard.");
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Failed to add WidgetID {WidgetID} to DashboardID {DashboardID}.", widgetId, dashboardId);
                return Result.Fail("Failed to add widget to dashboard.");
            }
        }

        public async Task<Result<IEnumerable<WidgetViewModel>>> GetAvailableForDashboardAsync(long dashboardId, CancellationToken cancellationToken = default)
        {
            try
            {
                var widgets = await _context.Widgets
                    .AsNoTracking()
                    .Where(x => x.IsActive && x.DataProvider.IsActive)
                    .OrderBy(x => x.WidgetName)
                    .Select(x => new WidgetViewModel
                    {
                        WidgetID = x.WidgetID,
                        WidgetName = x.WidgetName,
                        WidgetType = x.WidgetType,
                        DataProviderID = x.DataProviderID,
                        DataProvider = x.DataProvider.Name,
                        DataProviderUrl = x.DataProvider.DataSource,
                        DefaultConfig = x.DefaultConfig,
                        Description = x.Description,
                        IsActive = x.IsActive
                    })
                    .ToListAsync(cancellationToken);

                return Result<IEnumerable<WidgetViewModel>>.Succeed(widgets);
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Failed to retrieve available widgets for DashboardID {DashboardID}.", dashboardId);
                return Result<IEnumerable<WidgetViewModel>>.Fail("Failed to retrieve available widgets.");
            }
        }

        public async Task<Result<DashboardManageViewModel>> GetUserDashboardAsync(IEnumerable<string> roleNames, long id, string userId, CancellationToken cancellationToken = default)
        {
            try
            {
                var dashboardResult = await GetUserDashboardListAsync(roleNames, cancellationToken);

                if (!dashboardResult.IsSuccess || dashboardResult.Data is null)
                {
                    return Result<DashboardManageViewModel>.Fail(dashboardResult.Message ?? "No dashboards found for the user.");
                }

                var hasAccess = dashboardResult.Data.Any(x => x.DashboardID == id);

                if (!hasAccess)
                {
                    return Result<DashboardManageViewModel>.Fail("The requested dashboard is not accessible for the user.");
                }

                return await GetManageAsync(id, userId, cancellationToken);
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Failed to retrieve DashboardID {DashboardID} for UserID {UserID}.", id, userId);
                return Result<DashboardManageViewModel>.Fail("An error occurred while retrieving the user dashboard.");
            }
        }

        public async Task<Result<IEnumerable<DashboardMetadata>>> GetUserDashboardListAsync(IEnumerable<string> roleNames, CancellationToken cancellationToken = default)
        {
            try
            {
                var roles = roleNames?
                    .Where(x => !string.IsNullOrWhiteSpace(x))
                    .Select(x => x.Trim())
                    .Distinct(StringComparer.OrdinalIgnoreCase)
                    .ToArray();

                if (roles is not { Length: > 0 })
                    return Result<IEnumerable<DashboardMetadata>>.Fail("At least one role is required.");

                var dashboards = await _context.Dashboards
                    .AsNoTracking()
                    .Where(x => x.IsActive && x.Roles.Any(r => roles.Contains(r.Role)))
                    .OrderBy(x => x.DashboardName)
                    .Select(x => new DashboardMetadata
                    {
                        DashboardID = x.DashboardID,
                        DashboardName = x.DashboardName,
                        DisplayName = x.DisplayName
                    })
                    .ToListAsync(cancellationToken);

                return Result<IEnumerable<DashboardMetadata>>.Succeed(dashboards);
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Failed to retrieve dashboards for the supplied roles.");
                return Result<IEnumerable<DashboardMetadata>>.Fail("Failed to retrieve dashboards.");
            }
        }

        public async Task<Result<DashboardManageViewModel>> GetDefaultDashboardAsync(IEnumerable<string> roleNames, string userId, CancellationToken cancellationToken = default)
        {
            try
            {
                var dashboardResult = await GetUserDashboardListAsync(roleNames, cancellationToken);

                if (!dashboardResult.IsSuccess || dashboardResult.Data is null || !dashboardResult.Data.Any())
                {
                    return Result<DashboardManageViewModel>.Fail(dashboardResult.Message ?? "No dashboards found for the user.");
                }

                var defaultDashboard = dashboardResult.Data.First();

                return await GetManageAsync(defaultDashboard.DashboardID, userId, cancellationToken);
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Failed to retrieve the default dashboard.");
                return Result<DashboardManageViewModel>.Fail("Failed to retrieve the default dashboard.");
            }
        }

        public async Task<Result> RemoveWidgetAsync(long dashboardWidgetId, CancellationToken cancellationToken = default)
        {
            try
            {
                var dashboardWidget = await _context.WidgetInstances
                    .FirstOrDefaultAsync(
                        x => x.DashboardWidgetID == dashboardWidgetId,
                        cancellationToken);

                if (dashboardWidget is null)
                    return Result.Fail("Dashboard widget not found.");

                _context.WidgetInstances.Remove(dashboardWidget);

                await _context.SaveChangesAsync(cancellationToken);

                return Result.Succeed("Widget removed from dashboard successfully.");
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch (DbUpdateException ex)
            {
                _logger.LogError(ex, "Database error while removing DashboardWidgetID {DashboardWidgetID}.", dashboardWidgetId);
                return Result.Fail("Failed to remove widget from dashboard.");
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Failed to remove DashboardWidgetID {DashboardWidgetID}.", dashboardWidgetId);
                return Result.Fail("Failed to remove widget from dashboard.");
            }
        }

        public async Task<Result> SaveLayoutAsync(SaveLayoutDto model, string? userId, CancellationToken cancellationToken = default)
        {
            try
            {
                if (model is null || model.DashboardID <= 0)
                    return Result.Fail("Invalid dashboard.");

                if (model.Placements is null || model.Placements.Count == 0)
                    return Result.Fail("No widget placements provided.");

                if (model.Placements.Any(x =>
                        x.GridX < 0 ||
                        x.GridY < 0 ||
                        x.GridWidth <= 0 ||
                        x.GridHeight <= 0))
                {
                    return Result.Fail("Invalid widget placement dimensions.");
                }

                var dashboardExists = await _context.Dashboards
                    .AnyAsync(
                        x => x.DashboardID == model.DashboardID,
                        cancellationToken);

                if (!dashboardExists)
                    return Result.Fail("Dashboard not found.");

                var dashboardWidgetIds = model.Placements
                    .Select(x => x.DashboardWidgetID)
                    .Distinct()
                    .ToList();

                if (dashboardWidgetIds.Count != model.Placements.Count)
                    return Result.Fail("Duplicate widget placements were provided.");

                var dashboardWidgets = await _context.WidgetInstances
                    .Where(x =>
                        x.DashboardID == model.DashboardID &&
                        dashboardWidgetIds.Contains(x.DashboardWidgetID))
                    .ToListAsync(cancellationToken);

                if (dashboardWidgets.Count != dashboardWidgetIds.Count)
                    return Result.Fail("One or more widgets do not belong to this dashboard.");

                var scope = string.IsNullOrWhiteSpace(userId)
                    ? WidgetPlacementScope.GLOBAL
                    : WidgetPlacementScope.USER;

                await using var transaction = await _context.Database.BeginTransactionAsync(cancellationToken);

                var placements = await _context.WidgetPlacements
                    .Where(x =>
                        dashboardWidgetIds.Contains(x.DashboardWidgetID) &&
                        x.ScopeType == scope &&
                        (scope == WidgetPlacementScope.GLOBAL || x.UserID == userId))
                    .ToListAsync(cancellationToken);

                foreach (var item in model.Placements)
                {
                    var placement = placements.FirstOrDefault(
                        x => x.DashboardWidgetID == item.DashboardWidgetID);

                    if (placement is null)
                    {
                        placement = new DashboardWidgetPlacement
                        {
                            DashboardWidgetID = item.DashboardWidgetID,
                            ScopeType = scope,
                            UserID = scope == WidgetPlacementScope.USER ? userId : null,
                            TransDate = DateTime.UtcNow,
                            LastUpdatedBy = userId
                        };

                        _context.WidgetPlacements.Add(placement);
                    }

                    placement.GridX = item.GridX;
                    placement.GridY = item.GridY;
                    placement.GridWidth = item.GridWidth;
                    placement.GridHeight = item.GridHeight;
                    placement.LastUpdatedBy = userId;
                }

                await _context.SaveChangesAsync(cancellationToken);
                await transaction.CommitAsync(cancellationToken);

                return Result.Succeed("Dashboard layout saved successfully.");
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch (DbUpdateException ex)
            {
                _logger.LogError(ex, "Database error while saving layout for DashboardID {DashboardID}.", model?.DashboardID);
                return Result.Fail("Failed to save dashboard layout.");
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Failed to save layout for DashboardID {DashboardID}.", model?.DashboardID);
                return Result.Fail("Failed to save dashboard layout.");
            }
        }

        public async Task<Result> SaveWidgetConfigAsync(DashboardWidgetConfigDto model, string userId, CancellationToken cancellationToken = default)
        {
            try
            {
                if (model is null || model.DashboardWidgetID <= 0)
                    return Result.Fail("Invalid dashboard widget.");

                var dashboardWidget = await _context.WidgetInstances
                    .Include(x => x.Widget)
                    .FirstOrDefaultAsync(
                        x => x.DashboardWidgetID == model.DashboardWidgetID,
                        cancellationToken);

                if (dashboardWidget is null)
                    return Result.Fail("Dashboard widget not found.");

                // Validate configuration only when an override is supplied.
                if (!string.IsNullOrWhiteSpace(model.OverrideConfig))
                {
                    var configurationValidation =
                        await _drillDownValidator.ValidateAsync(
                            model.OverrideConfig,
                            dashboardWidget.Widget.WidgetType,
                            dashboardWidget.WidgetID,
                            cancellationToken);

                    if (!configurationValidation.IsSuccess)
                    {
                        return configurationValidation;
                    }
                }

                // Null or empty configuration resets the instance
                // to its default configuration.
                dashboardWidget.OverrideConfig =
                    string.IsNullOrWhiteSpace(model.OverrideConfig)
                        ? null
                        : model.OverrideConfig;

                dashboardWidget.LastUpdatedBy = userId;

                await _context.SaveChangesAsync(cancellationToken);

                return Result.Succeed(
                    "Widget configuration saved successfully.");
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch (DbUpdateException ex)
            {
                _logger.LogError(
                    ex,
                    "Database error while saving configuration for DashboardWidgetID {DashboardWidgetID}.",
                    model?.DashboardWidgetID);

                return Result.Fail(
                    "Failed to save widget configuration.");
            }
            catch (Exception ex)
            {
                _logger.LogError(
                    ex,
                    "Failed to save configuration for DashboardWidgetID {DashboardWidgetID}.",
                    model?.DashboardWidgetID);

                return Result.Fail(
                    "Failed to save widget configuration.");
            }
        }

        public async Task<Result> SaveDashboardFilterConfigAsync(
    SaveDashboardFilterConfigDto model,
    string userId,
    CancellationToken cancellationToken = default)
        {
            try
            {
                if (model is null || model.DashboardID <= 0)
                    return Result.Fail("Invalid dashboard.");

                var dashboard = await _context.Dashboards
                    .FirstOrDefaultAsync(x => x.DashboardID == model.DashboardID, cancellationToken);

                if (dashboard is null)
                    return Result.Fail("Dashboard not found.");

                var validation = await _dashboardFilterValidator
                    .ValidateAsync(model.FilterConfig, cancellationToken);

                if (!validation.IsSuccess)
                    return validation;

                dashboard.FilterConfig = string.IsNullOrWhiteSpace(model.FilterConfig)
                    ? null
                    : model.FilterConfig;

                dashboard.LastUpdatedBy = userId;

                await _context.SaveChangesAsync(cancellationToken);

                return Result.Succeed("Dashboard filter configuration saved successfully.");
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch (DbUpdateException ex)
            {
                _logger.LogError(ex, "Database error while saving filter configuration for DashboardID {DashboardID}.", model?.DashboardID);
                return Result.Fail("Failed to save dashboard filter configuration.");
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Failed to save filter configuration for DashboardID {DashboardID}.", model?.DashboardID);
                return Result.Fail("Failed to save dashboard filter configuration.");
            }
        }

        public async Task<Result<WidgetDefinitionDto>> ResolveDrillDownAsync(DrillDownRequestDto model, IEnumerable<string> roleNames, string userId, CancellationToken cancellationToken = default)
        {
            try
            {
                if (model is null ||
                    model.DashboardID <= 0 ||
                    model.DashboardWidgetID <= 0)
                {
                    return Result<WidgetDefinitionDto>.Fail(
                        "Invalid drill-down request.");
                }

                if (string.IsNullOrWhiteSpace(userId))
                {
                    return Result<WidgetDefinitionDto>.Fail(
                        "Authenticated user is required.");
                }

                // Normalize roles using the existing dashboard convention.
                var roles = roleNames?
                    .Where(x => !string.IsNullOrWhiteSpace(x))
                    .Select(x => x.Trim())
                    .Distinct(StringComparer.OrdinalIgnoreCase)
                    .ToArray();

                if (roles is not { Length: > 0 })
                {
                    return Result<WidgetDefinitionDto>.Fail(
                        "At least one role is required.");
                }

                // Verify access to the original dashboard.
                var hasAccess = await _context.Dashboards
                    .AsNoTracking()
                    .AnyAsync(
                        x =>
                            x.DashboardID == model.DashboardID &&
                            x.IsActive &&
                            x.Roles.Any(r => roles.Contains(r.Role)),
                        cancellationToken);

                if (!hasAccess)
                {
                    return Result<WidgetDefinitionDto>.Fail(
                        "The requested dashboard is not accessible for the user.");
                }

                // Resolve the configured action path only after
                // verifying dashboard access.
                return await _drillDownResolver.ResolveAsync(
                    model,
                    cancellationToken);
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch (Exception ex)
            {
                _logger.LogError(
                    ex,
                    "Failed to resolve drill-down for DashboardID {DashboardID}, " +
                    "DashboardWidgetID {DashboardWidgetID}, UserID {UserID}.",
                    model?.DashboardID,
                    model?.DashboardWidgetID,
                    userId);

                return Result<WidgetDefinitionDto>.Fail(
                    "Failed to resolve drill-down target.");
            }
        }

        public async Task<Result<WidgetDefinitionDto>> ResolveAdminDrillDownAsync(DrillDownRequestDto model, CancellationToken cancellationToken = default)
        {
            try
            {
                return await _drillDownResolver.ResolveAsync(model, cancellationToken);
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error resolving admin drill-down for DashboardID {DashboardID}, DashboardWidgetID {DashboardWidgetID}.", model?.DashboardID, model?.DashboardWidgetID);

                return Result<WidgetDefinitionDto>.Fail("Failed to resolve drill-down target.");
            }
        }
    }
}
