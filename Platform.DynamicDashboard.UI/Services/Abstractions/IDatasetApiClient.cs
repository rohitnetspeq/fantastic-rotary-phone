using Platform.DynamicDashboard.Contracts.DTOs.DynamicReport;
using Platform.DynamicDashboard.Contracts.Response;

namespace Platform.DynamicDashboard.UI.Services.Abstractions
{
    public interface IDatasetApiClient
    {
        Task<ApiResponseDto<List<DatasetDefinitionViewModel>>?> GetAllAsync(CancellationToken cancellationToken = default);
        Task<ApiResponseDto<List<ActiveDatasetDescriptorDto>>?> GetActiveDescriptorsAsync(CancellationToken cancellationToken = default);
        Task<ApiResponseDto<DatasetDefinitionViewModel>?> GetByIdAsync(long id, CancellationToken cancellationToken = default);
        Task<ApiResponseDto<List<DomainRootSummaryDto>>?> GetDomainRootsAsync(CancellationToken cancellationToken = default);
        Task<ApiResponseDto<DomainRootFieldsDto>?> GetDomainRootFieldsAsync(string rootKey, CancellationToken cancellationToken = default);
        Task<ApiResponseDto<List<JsonSchemaSampleRowDto>>?> GetJsonSchemaSamplesAsync(string rootKey, string sourcePath, CancellationToken cancellationToken = default);
        Task<ApiResponseDto<List<JsonSchemaDiscoveredFieldDto>>?> DiscoverJsonSchemaFieldsAsync(JsonSchemaDiscoveryRequestDto request, CancellationToken cancellationToken = default);
        Task<ApiResponseDto<DatasetDefinitionViewModel>?> SaveAsync(DatasetDefinitionViewModel model, CancellationToken cancellationToken = default);
        Task<ApiResponseDto<bool>?> SetActiveAsync(long id, bool isActive, CancellationToken cancellationToken = default);
        Task<ApiResponseDto<bool>?> DeleteAsync(long id, CancellationToken cancellationToken = default);
        Task<ApiResponseDto<List<Dictionary<string, object?>>>?> PreviewAsync(DatasetDefinitionViewModel model, CancellationToken cancellationToken = default);
        Task<ApiResponseDto<List<string>>?> GetFilterOptionsAsync(string datasetKey, DatasetFilterOptionsRequest request, CancellationToken cancellationToken = default);
    }
}
