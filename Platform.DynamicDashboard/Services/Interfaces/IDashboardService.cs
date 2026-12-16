using Platform.DynamicDashboard.Contracts;
using Platform.DynamicDashboard.Contracts.DTOs;
using Platform.DynamicDashboard.Contracts.Response;
using Platform.DynamicDashboard.Contracts.ViewModels.Dashboard;
using Platform.DynamicDashboard.Contracts.ViewModels.Widget;
using Platform.DynamicDashboard.Contracts.DTOs.DrillDown;
using Platform.DynamicDashboard.Contracts.DTOs.Filters;

namespace Platform.DynamicDashboard.Services.Interfaces
{
    public interface IDashboardService
    {
        Task<PaginatedResult<DashboardViewModel>> GetPagedAsync(FilterQuery filter, CancellationToken cancellationToken = default);
        Task<Result<DashboardViewModel>> GetAsync(long id, CancellationToken cancellationToken = default);
        Task<Result> SaveAsync(DashboardViewModel model, string userId, CancellationToken cancellationToken = default);
        Task<Result<DashboardManageViewModel>> GetManageAsync(long id, string? userId, CancellationToken cancellationToken = default);
        Task<Result> AddWidgetAsync(long dashboardId, long widgetId, CancellationToken cancellationToken = default);
        Task<Result> RemoveWidgetAsync(long dashboardWidgetId, CancellationToken cancellationToken = default);
        Task<Result> SaveLayoutAsync(SaveLayoutDto model, string? userId, CancellationToken cancellationToken = default);
        Task<Result<IEnumerable<WidgetViewModel>>> GetAvailableForDashboardAsync(long dashboardId, CancellationToken cancellationToken = default);
        Task<Result<IEnumerable<DashboardMetadata>>> GetUserDashboardListAsync(IEnumerable<string> roleNames, CancellationToken cancellationToken = default);
        Task<Result<DashboardManageViewModel>> GetDefaultDashboardAsync(IEnumerable<string> roleNames, string userId, CancellationToken cancellationToken = default);
        Task<Result<DashboardManageViewModel>> GetUserDashboardAsync(IEnumerable<string> roleNames, long id, string userId, CancellationToken cancellationToken = default);
        Task<Result> SaveWidgetConfigAsync(DashboardWidgetConfigDto model, string userId, CancellationToken cancellationToken = default);
        Task<Result> SaveDashboardFilterConfigAsync(SaveDashboardFilterConfigDto model, string userId, CancellationToken cancellationToken = default);
        Task<Result<WidgetDefinitionDto>> ResolveDrillDownAsync(DrillDownRequestDto model, IEnumerable<string> roleNames, string userId, CancellationToken cancellationToken = default);
        Task<Result<WidgetDefinitionDto>> ResolveAdminDrillDownAsync(DrillDownRequestDto model, CancellationToken cancellationToken = default);
    }
}
