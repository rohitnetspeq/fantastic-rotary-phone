using ATOGRegistration.DynamicDashboard.Contracts;
using ATOGRegistration.DynamicDashboard.Contracts.DTOs;
using ATOGRegistration.DynamicDashboard.Contracts.Response;
using ATOGRegistration.DynamicDashboard.Contracts.ViewModels.Dashboard;
using ATOGRegistration.DynamicDashboard.Contracts.ViewModels.Widget;
using ATOGRegistration.DynamicDashboard.Contracts.DTOs.DrillDown;
using ATOGRegistration.DynamicDashboard.Contracts.DTOs.Filters;

namespace ATOGRegistration.DynamicDashboard.UI.Services.Abstractions
{
    public interface IDashboardApiClient
    {
        // User dashboard operations
        Task<ApiResponseDto<IEnumerable<DashboardMetadata>>?> GetUserDashboardsAsync(CancellationToken cancellationToken = default);
        Task<ApiResponseDto<DashboardManageViewModel>?> GetDefaultDashboardAsync(CancellationToken cancellationToken = default);
        Task<ApiResponseDto<DashboardManageViewModel>?> GetUserDashboardAsync(long dashboardId, CancellationToken cancellationToken = default);
        Task<ApiResponseDto<string>?> SaveUserLayoutAsync(SaveLayoutDto model, CancellationToken cancellationToken = default);


        // Dashboard administration
        Task<ApiResponseDto<PaginatedResult<DashboardViewModel>>?> GetDashboardsAsync(FilterQuery query, CancellationToken cancellationToken = default);
        Task<ApiResponseDto<DashboardViewModel>?> GetDashboardAsync(long id, CancellationToken cancellationToken = default);
        Task<ApiResponseDto<string>?> SaveDashboardAsync(DashboardViewModel model, CancellationToken cancellationToken = default);
        Task<ApiResponseDto<DashboardManageViewModel>?> GetDashboardManageAsync(long id, CancellationToken cancellationToken = default);
        Task<ApiResponseDto<string>?> AddWidgetAsync(long dashboardId, long widgetId, CancellationToken cancellationToken = default);
        Task<ApiResponseDto<string>?> RemoveWidgetAsync(long dashboardWidgetId, CancellationToken cancellationToken = default);
        Task<ApiResponseDto<IEnumerable<WidgetViewModel>>?> GetAvailableWidgetsAsync(long dashboardId, CancellationToken cancellationToken = default);
        Task<ApiResponseDto<string>?> SaveDashboardLayoutAsync(SaveLayoutDto model, CancellationToken cancellationToken = default);
        Task<ApiResponseDto<string>?> SaveWidgetConfigAsync(DashboardWidgetConfigDto model, CancellationToken cancellationToken = default);
        Task<ApiResponseDto<string>?> SaveDashboardFilterConfigAsync(SaveDashboardFilterConfigDto model, CancellationToken cancellationToken = default);
        Task<ApiResponseDto<WidgetDefinitionDto>?> ResolveDrillDownAsync(DrillDownRequestDto model, CancellationToken cancellationToken = default);
        Task<ApiResponseDto<WidgetDefinitionDto>?> ResolveAdminDrillDownAsync(DrillDownRequestDto model, CancellationToken cancellationToken = default);
    }
}
