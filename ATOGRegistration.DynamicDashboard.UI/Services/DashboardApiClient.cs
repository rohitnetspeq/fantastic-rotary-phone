using ATOGRegistration.DynamicDashboard.Contracts;
using ATOGRegistration.DynamicDashboard.Contracts.DTOs;
using ATOGRegistration.DynamicDashboard.Contracts.DTOs.DrillDown;
using ATOGRegistration.DynamicDashboard.Contracts.DTOs.Filters;
using ATOGRegistration.DynamicDashboard.Contracts.Response;
using ATOGRegistration.DynamicDashboard.Contracts.ViewModels.Dashboard;
using ATOGRegistration.DynamicDashboard.Contracts.ViewModels.Widget;
using ATOGRegistration.DynamicDashboard.UI.Services.Abstractions;
using ATOGRegistration.Http.Abstractions;

namespace ATOGRegistration.DynamicDashboard.UI.Services
{
    internal sealed class DashboardApiClient : IDashboardApiClient
    {
        private const string UserBaseUrl = "api/dashboards";
        private const string AdminBaseUrl = "api/admin/dashboards";

        private readonly IHttpService _httpService;

        public DashboardApiClient(IHttpService httpService)
        {
            _httpService = httpService;
        }

        // User dashboard operations

        public Task<ApiResponseDto<IEnumerable<DashboardMetadata>>?> GetUserDashboardsAsync(CancellationToken cancellationToken = default)
        {
            return _httpService.GetAsync<ApiResponseDto<IEnumerable<DashboardMetadata>>>(UserBaseUrl, cancellationToken);
        }

        public Task<ApiResponseDto<DashboardManageViewModel>?> GetDefaultDashboardAsync(CancellationToken cancellationToken = default)
        {
            return _httpService.GetAsync<ApiResponseDto<DashboardManageViewModel>>($"{UserBaseUrl}/default", cancellationToken);
        }

        public Task<ApiResponseDto<DashboardManageViewModel>?> GetUserDashboardAsync(long dashboardId, CancellationToken cancellationToken = default)
        {
            return _httpService.GetAsync<ApiResponseDto<DashboardManageViewModel>>($"{UserBaseUrl}/{dashboardId}", cancellationToken);
        }

        public Task<ApiResponseDto<string>?> SaveUserLayoutAsync(SaveLayoutDto model, CancellationToken cancellationToken = default)
        {
            return _httpService.PostAsync<ApiResponseDto<string>>($"{UserBaseUrl}/layout", model, cancellationToken);
        }

        // Dashboard administration

        public Task<ApiResponseDto<PaginatedResult<DashboardViewModel>>?> GetDashboardsAsync(FilterQuery query, CancellationToken cancellationToken = default)
        {
            var url = ApiQueryStringBuilder.AddFilterQuery(AdminBaseUrl, query);

            return _httpService.GetAsync<ApiResponseDto<PaginatedResult<DashboardViewModel>>>(url, cancellationToken);
        }

        public Task<ApiResponseDto<DashboardViewModel>?> GetDashboardAsync(long id, CancellationToken cancellationToken = default)
        {
            return _httpService.GetAsync<ApiResponseDto<DashboardViewModel>>($"{AdminBaseUrl}/{id}", cancellationToken);
        }

        public Task<ApiResponseDto<string>?> SaveDashboardAsync(DashboardViewModel model, CancellationToken cancellationToken = default)
        {
            return _httpService.PostAsync<ApiResponseDto<string>>($"{AdminBaseUrl}/save", model, cancellationToken);
        }

        public Task<ApiResponseDto<DashboardManageViewModel>?> GetDashboardManageAsync(long id, CancellationToken cancellationToken = default)
        {
            return _httpService.GetAsync<ApiResponseDto<DashboardManageViewModel>>($"{AdminBaseUrl}/{id}/manage", cancellationToken);
        }

        public Task<ApiResponseDto<string>?> AddWidgetAsync(long dashboardId, long widgetId, CancellationToken cancellationToken = default)
        {
            return _httpService.PostAsync<ApiResponseDto<string>>($"{AdminBaseUrl}/{dashboardId}/widgets/{widgetId}", new { }, cancellationToken);
        }

        public Task<ApiResponseDto<string>?> RemoveWidgetAsync(long dashboardWidgetId, CancellationToken cancellationToken = default)
        {
            return _httpService.DeleteAsync<ApiResponseDto<string>>($"{AdminBaseUrl}/widgets/{dashboardWidgetId}", cancellationToken);
        }

        public Task<ApiResponseDto<IEnumerable<WidgetViewModel>>?> GetAvailableWidgetsAsync(long dashboardId, CancellationToken cancellationToken = default)
        {
            return _httpService.GetAsync<ApiResponseDto<IEnumerable<WidgetViewModel>>>($"{AdminBaseUrl}/{dashboardId}/available-widgets", cancellationToken);
        }

        public Task<ApiResponseDto<string>?> SaveDashboardLayoutAsync(SaveLayoutDto model, CancellationToken cancellationToken = default)
        {
            return _httpService.PostAsync<ApiResponseDto<string>>($"{AdminBaseUrl}/{model.DashboardID}/layout", model, cancellationToken);
        }

        public Task<ApiResponseDto<string>?> SaveWidgetConfigAsync(DashboardWidgetConfigDto model, CancellationToken cancellationToken = default)
        {
            return _httpService.PostAsync<ApiResponseDto<string>>($"{AdminBaseUrl}/widgets/{model.DashboardWidgetID}/configuration", model, cancellationToken);
        }
        public Task<ApiResponseDto<string>?> SaveDashboardFilterConfigAsync(SaveDashboardFilterConfigDto model, CancellationToken cancellationToken = default)
        {
            return _httpService.PostAsync<ApiResponseDto<string>>($"{AdminBaseUrl}/filters/configuration", model, cancellationToken);
        }

        public Task<ApiResponseDto<WidgetDefinitionDto>?> ResolveAdminDrillDownAsync(DrillDownRequestDto model, CancellationToken cancellationToken = default)
        {
            return _httpService.PostAsync<ApiResponseDto<WidgetDefinitionDto>>($"{AdminBaseUrl}/drilldown/resolve", model, cancellationToken);
        }

        public Task<ApiResponseDto<WidgetDefinitionDto>?> ResolveDrillDownAsync(DrillDownRequestDto model, CancellationToken cancellationToken = default)
        {
            return _httpService.PostAsync<ApiResponseDto<WidgetDefinitionDto>>($"{UserBaseUrl}/drilldown/resolve", model, cancellationToken);
        }
    }
}
