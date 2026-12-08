using ATOGRegistration.DynamicDashboard.Contracts;
using ATOGRegistration.DynamicDashboard.Contracts.DTOs;
using ATOGRegistration.DynamicDashboard.Contracts.Response;
using ATOGRegistration.DynamicDashboard.Contracts.ViewModels.Dashboard;
using ATOGRegistration.DynamicDashboard.Contracts.ViewModels.Widget;
using ATOGRegistration.DynamicDashboard.Contracts.DTOs.DrillDown;
using ATOGRegistration.DynamicDashboard.Contracts.DTOs.Filters;

namespace ATOGRegistration.DynamicDashboard.Services.Interfaces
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
