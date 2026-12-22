using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using ATOGRegistration.DynamicDashboard.Contracts;
using ATOGRegistration.DynamicDashboard.Contracts.Response;
using ATOGRegistration.DynamicDashboard.Contracts.ViewModels.Widget;
using ATOGRegistration.DynamicDashboard.Data;
using ATOGRegistration.DynamicDashboard.Data.Entities;
using ATOGRegistration.DynamicDashboard.Services.Interfaces;

namespace ATOGRegistration.DynamicDashboard.Services
{
    internal class WidgetService : IWidgetService
    {
        private readonly DynamicDashboardDbContext _context;
        private readonly ILogger<WidgetService> _logger;

        private readonly DrillDownConfigurationValidator
            _drillDownValidator;

        public WidgetService(
            DynamicDashboardDbContext context,
            ILogger<WidgetService> logger,
            DrillDownConfigurationValidator drillDownValidator)
        {
            _context = context;
            _logger = logger;
            _drillDownValidator = drillDownValidator;
        }

        public async Task<Result<WidgetViewModel>> GetAsync(long id, CancellationToken cancellationToken = default)
        {
            try
            {
                var widget = await _context.Widgets
                    .AsNoTracking()
                    .Where(x => x.WidgetID == id && x.IsActive)
                    .Include(x => x.DataProvider)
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
                    .FirstOrDefaultAsync(cancellationToken);

                if (widget == null)
                    return Result<WidgetViewModel>.Fail("Widget not found.");

                return Result<WidgetViewModel>.Succeed(widget);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Failed to retrieve widget.");
                return Result<WidgetViewModel>.Fail("Failed to get widget");
            }
        }

        public async Task<PaginatedResult<WidgetViewModel>> GetPagedAsync(FilterQuery filter, CancellationToken cancellationToken = default)
        {
            try
            {
                var page = Math.Max(filter.PageNo, 1);
                var pageSize = Math.Clamp(filter.PageSize, 1, 100);

                var query = _context.Widgets
                    .AsNoTracking()
                    .Where(x => x.IsActive);

                if (!string.IsNullOrWhiteSpace(filter.SearchTerm))
                {
                    var searchTerm = filter.SearchTerm.Trim();

                    query = query.Where(x =>
                        x.WidgetName.Contains(searchTerm));
                }

                var total = await query.CountAsync();

                var widgets = await query
                    .Include(x => x.DataProvider)
                    .OrderBy(x => x.WidgetName)
                    .ThenBy(x => x.DataProviderID)
                    .Skip((page - 1) * pageSize)
                    .Take(pageSize)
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

                return PaginatedResult<WidgetViewModel>.Create(widgets, total, page, pageSize);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Failed to retrieve paginated widgets.");
                return PaginatedResult<WidgetViewModel>.Fail("Failed to get widgets.");
            }
        }

        public async Task<Result> SaveAsync(WidgetViewModel model, string userId, CancellationToken cancellationToken = default)
        {
            try
            {
                if (model is null)
                    return Result.Fail("Invalid widget.");

                if (string.IsNullOrWhiteSpace(model.WidgetName))
                    return Result.Fail("Widget name is required.");

                if (string.IsNullOrWhiteSpace(model.WidgetType))
                    return Result.Fail("Widget type is required.");

                if (model.DataProviderID <= 0)
                    return Result.Fail("Data provider is required.");

                // Verify that the data provider exists and is active.
                var dataProviderExists = await _context.DataProviders
                    .AnyAsync(
                        x => x.DataProviderID == model.DataProviderID && x.IsActive,
                        cancellationToken);

                if (!dataProviderExists)
                    return Result.Fail("Selected data provider does not exist or is inactive.");

                var widgetName = model.WidgetName.Trim();

                var isNew = model.WidgetID is null || model.WidgetID == 0;

                // Prevent duplicate widget names within the same data provider.
                var duplicateExists = await _context.Widgets
                    .AnyAsync(
                        x => x.DataProviderID == model.DataProviderID
                             && x.WidgetName == widgetName
                             && x.WidgetID != model.WidgetID,
                        cancellationToken);

                if (duplicateExists)
                    return Result.Fail("A widget with this name already exists for the selected data provider.");

                // Validate widget configuration and drill-down actions.
                var configurationValidation =
                    await _drillDownValidator.ValidateAsync(
                        model.DefaultConfig,
                        model.WidgetType.Trim(),
                        model.WidgetID,
                        cancellationToken);

                if (!configurationValidation.IsSuccess)
                {
                    return configurationValidation;
                }

                    if (isNew)
                {
                    var widget = new Widget
                    {
                        WidgetName = widgetName,
                        Description = model.Description?.Trim(),
                        DataProviderID = model.DataProviderID,
                        WidgetType = model.WidgetType.Trim(),
                        DefaultConfig = model.DefaultConfig,
                        IsActive = true,
                        TransData = DateTime.UtcNow,
                        LastUpdatedBy = userId
                    };

                    _context.Widgets.Add(widget);
                }
                else
                {
                    var widget = await _context.Widgets
                        .FirstOrDefaultAsync(
                            x => x.WidgetID == model.WidgetID,
                            cancellationToken);

                    if (widget is null)
                        return Result.Fail("Widget not found.");

                    widget.WidgetName = widgetName;
                    widget.Description = model.Description?.Trim();
                    widget.DataProviderID = model.DataProviderID;
                    widget.WidgetType = model.WidgetType.Trim();
                    widget.DefaultConfig = model.DefaultConfig;
                    widget.LastUpdatedBy = userId;
                }

                await _context.SaveChangesAsync(cancellationToken);

                return Result.Succeed(
                    isNew
                        ? "Widget created successfully."
                        : "Widget updated successfully.");
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch (DbUpdateException ex)
            {
                _logger.LogError(ex, "Database error while saving widget.");

                return Result.Fail("Failed to save widget. Check the supplied data and try again.");
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Failed to save widget.");

                return Result.Fail("Failed to save widget.");
            }
        }
    }
}
