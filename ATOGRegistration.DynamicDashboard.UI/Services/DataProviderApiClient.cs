using ATOGRegistration.DynamicDashboard.Contracts;
using ATOGRegistration.DynamicDashboard.Contracts.DTOs;
using ATOGRegistration.DynamicDashboard.Contracts.Response;
using ATOGRegistration.DynamicDashboard.Contracts.ViewModels.DataProvider;
using ATOGRegistration.DynamicDashboard.UI.Services.Abstractions;
using ATOGRegistration.Http.Abstractions;

namespace ATOGRegistration.DynamicDashboard.UI.Services
{
    internal sealed class DataProviderApiClient : IDataProviderApiClient
    {
        private const string BaseUrl = "api/data-providers";

        private readonly IHttpService _httpService;

        public DataProviderApiClient(IHttpService httpService)
        {
            _httpService = httpService;
        }

        public Task<ApiResponseDto<List<DataProviderViewModel>>?> GetAllAsync(CancellationToken cancellationToken = default)
        {
            return _httpService.GetAsync<ApiResponseDto<List<DataProviderViewModel>>>(BaseUrl, cancellationToken);
        }

        public Task<ApiResponseDto<PaginatedResult<DataProviderViewModel>>?> GetPagedAsync(FilterQuery query, CancellationToken cancellationToken = default)
        {
            var url = ApiQueryStringBuilder.AddFilterQuery($"{BaseUrl}/paged", query);

            return _httpService.GetAsync<ApiResponseDto<PaginatedResult<DataProviderViewModel>>>(url, cancellationToken);
        }

        public Task<ApiResponseDto<DataProviderViewModel>?> GetByIdAsync(long id, CancellationToken cancellationToken = default)
        {
            return _httpService.GetAsync<ApiResponseDto<DataProviderViewModel>>($"{BaseUrl}/{id}", cancellationToken);
        }

        public Task<ApiResponseDto<DataProviderDto>?> GetByKeyAsync(string providerKey, CancellationToken cancellationToken = default)
        {
            return _httpService.GetAsync<ApiResponseDto<DataProviderDto>>($"{BaseUrl}/by-key/{Uri.EscapeDataString(providerKey)}", cancellationToken);
        }

        public Task<ApiResponseDto<string>?> SaveAsync(DataProviderViewModel model, CancellationToken cancellationToken = default)
        {
            return _httpService.PostAsync<ApiResponseDto<string>>($"{BaseUrl}/save", model, cancellationToken);
        }
    }
}
