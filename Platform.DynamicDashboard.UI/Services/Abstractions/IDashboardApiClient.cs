using Platform.DynamicDashboard.Contracts;
using Platform.DynamicDashboard.Contracts.DTOs;
using Platform.DynamicDashboard.Contracts.Response;
using Platform.DynamicDashboard.Contracts.ViewModels.Dashboard;
using Platform.DynamicDashboard.Contracts.ViewModels.Widget;
using Platform.DynamicDashboard.Contracts.DTOs.DrillDown;
using Platform.DynamicDashboard.Contracts.DTOs.Filters;

namespace Platform.DynamicDashboard.UI.Services.Abstractions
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
