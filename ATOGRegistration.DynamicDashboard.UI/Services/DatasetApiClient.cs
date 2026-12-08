using ATOGRegistration.DynamicDashboard.Contracts.DTOs.DynamicReport;
using ATOGRegistration.DynamicDashboard.Contracts.Response;
using ATOGRegistration.DynamicDashboard.UI.Services.Abstractions;
using ATOGRegistration.Http.Abstractions;

namespace ATOGRegistration.DynamicDashboard.UI.Services
{
    internal sealed class DatasetApiClient : IDatasetApiClient
    {
        private const string BaseUrl = "api/datasets";

        private readonly IHttpService _httpService;

        public DatasetApiClient(IHttpService httpService)
        {
            _httpService = httpService;
        }

        public Task<ApiResponseDto<List<DatasetDefinitionViewModel>>?> GetAllAsync(CancellationToken cancellationToken = default)
        {
            return _httpService.GetAsync<ApiResponseDto<List<DatasetDefinitionViewModel>>>(BaseUrl, cancellationToken);
        }

        public Task<ApiResponseDto<List<ActiveDatasetDescriptorDto>>?> GetActiveDescriptorsAsync(CancellationToken cancellationToken = default)
        {
            return _httpService.GetAsync<ApiResponseDto<List<ActiveDatasetDescriptorDto>>>($"{BaseUrl}/active", cancellationToken);
        }

        public Task<ApiResponseDto<DatasetDefinitionViewModel>?> GetByIdAsync(long id, CancellationToken cancellationToken = default)
        {
            return _httpService.GetAsync<ApiResponseDto<DatasetDefinitionViewModel>>($"{BaseUrl}/{id}", cancellationToken);
        }

        public Task<ApiResponseDto<List<DomainRootSummaryDto>>?> GetDomainRootsAsync(CancellationToken cancellationToken = default)
        {
            return _httpService.GetAsync<ApiResponseDto<List<DomainRootSummaryDto>>>($"{BaseUrl}/catalog/roots", cancellationToken);
        }

        public Task<ApiResponseDto<DomainRootFieldsDto>?> GetDomainRootFieldsAsync(string rootKey, CancellationToken cancellationToken = default)
        {
            var encodedRoot = Uri.EscapeDataString(rootKey);
            return _httpService.GetAsync<ApiResponseDto<DomainRootFieldsDto>>($"{BaseUrl}/catalog/roots/{encodedRoot}/fields", cancellationToken);
        }

        public Task<ApiResponseDto<List<JsonSchemaSampleRowDto>>?> GetJsonSchemaSamplesAsync(string rootKey, string sourcePath, CancellationToken cancellationToken = default)
        {
            var encodedRoot = Uri.EscapeDataString(rootKey);
            var encodedPath = Uri.EscapeDataString(sourcePath);
            return _httpService.GetAsync<ApiResponseDto<List<JsonSchemaSampleRowDto>>>($"{BaseUrl}/catalog/roots/{encodedRoot}/json-samples?sourcePath={encodedPath}", cancellationToken);
        }

        public Task<ApiResponseDto<List<JsonSchemaDiscoveredFieldDto>>?> DiscoverJsonSchemaFieldsAsync(JsonSchemaDiscoveryRequestDto request, CancellationToken cancellationToken = default)
        {
            return _httpService.PostAsync<ApiResponseDto<List<JsonSchemaDiscoveredFieldDto>>>($"{BaseUrl}/catalog/roots/json-fields", request, cancellationToken);
        }

        public Task<ApiResponseDto<DatasetDefinitionViewModel>?> SaveAsync(DatasetDefinitionViewModel model, CancellationToken cancellationToken = default)
        {
            return _httpService.PostAsync<ApiResponseDto<DatasetDefinitionViewModel>>(BaseUrl, model, cancellationToken);
        }

        public Task<ApiResponseDto<bool>?> SetActiveAsync(long id, bool isActive, CancellationToken cancellationToken = default)
        {
            return _httpService.PostAsync<ApiResponseDto<bool>>($"{BaseUrl}/{id}/active?isActive={isActive}", null!, cancellationToken);
        }

        public Task<ApiResponseDto<bool>?> DeleteAsync(long id, CancellationToken cancellationToken = default)
        {
            return _httpService.DeleteAsync<ApiResponseDto<bool>>($"{BaseUrl}/{id}", cancellationToken);
        }

        public Task<ApiResponseDto<List<Dictionary<string, object?>>>?> PreviewAsync(DatasetDefinitionViewModel model, CancellationToken cancellationToken = default)
        {
            return _httpService.PostAsync<ApiResponseDto<List<Dictionary<string, object?>>>>($"{BaseUrl}/preview", model, cancellationToken);
        }

        public Task<ApiResponseDto<List<string>>?> GetFilterOptionsAsync(string datasetKey, DatasetFilterOptionsRequest request, CancellationToken cancellationToken = default)
        {
            var encodedKey = Uri.EscapeDataString(datasetKey);
            return _httpService.PostAsync<ApiResponseDto<List<string>>>($"{BaseUrl}/{encodedKey}/filter-options", request, cancellationToken);
        }
    }
}
