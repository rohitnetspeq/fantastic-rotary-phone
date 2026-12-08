using ATOGRegistration.DynamicDashboard.Contracts;
using ATOGRegistration.DynamicDashboard.Contracts.Response;
using ATOGRegistration.DynamicDashboard.Contracts.ViewModels.Widget;
using ATOGRegistration.DynamicDashboard.UI.Services.Abstractions;
using ATOGRegistration.Http.Abstractions;

namespace ATOGRegistration.DynamicDashboard.UI.Services
{
    internal class WidgetApiClient : IWidgetApiClient
    {
        private const string BaseUrl = "api/admin/widgets";

        private readonly IHttpService _httpService;

        public WidgetApiClient(IHttpService httpService)
        {
            _httpService = httpService;
        }

        public Task<ApiResponseDto<PaginatedResult<WidgetViewModel>>?> GetWidgetsAsync(FilterQuery query, CancellationToken cancellationToken = default)
        {
            var url = ApiQueryStringBuilder.AddFilterQuery(BaseUrl, query);

            return _httpService.GetAsync<ApiResponseDto<PaginatedResult<WidgetViewModel>>>(url, cancellationToken);
        }

        public Task<ApiResponseDto<WidgetViewModel>?> GetWidgetAsync(long id, CancellationToken cancellationToken = default)
        {
            return _httpService.GetAsync<ApiResponseDto<WidgetViewModel>>($"{BaseUrl}/{id}", cancellationToken);
        }

        public Task<ApiResponseDto<string>?> SaveWidgetAsync(WidgetViewModel model, CancellationToken cancellationToken = default)
        {
            return _httpService.PostAsync<ApiResponseDto<string>>($"{BaseUrl}/save", model, cancellationToken);
        }
    }
}
