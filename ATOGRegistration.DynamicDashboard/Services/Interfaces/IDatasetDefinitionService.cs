using ATOGRegistration.DynamicDashboard.Contracts.DTOs.DynamicReport;

namespace ATOGRegistration.DynamicDashboard.Services.Interfaces
{
    public interface IDatasetDefinitionService
    {
        Task<List<ActiveDatasetDescriptorDto>> GetActiveDescriptorsAsync(CancellationToken ct = default);
        Task<List<DatasetDefinitionViewModel>> GetAllAsync(CancellationToken ct = default);
        Task<DatasetDefinitionViewModel?> GetByIdAsync(long id, CancellationToken ct = default);
        Task<DatasetDefinitionViewModel?> GetByKeyAsync(string datasetKey, CancellationToken ct = default);
        List<DomainRootSummaryDto> GetDomainRoots();
        DomainRootFieldsDto GetDomainRootFields(string rootKey);
        Task<List<JsonSchemaSampleRowDto>> GetJsonSchemaSamplesAsync(string rootKey, string sourcePath, CancellationToken ct = default);
        Task<List<JsonSchemaDiscoveredFieldDto>> DiscoverJsonSchemaFieldsAsync(JsonSchemaDiscoveryRequestDto request, CancellationToken ct = default);
        Task<DatasetDefinitionViewModel> SaveAsync(DatasetDefinitionViewModel model, string? updatedBy = null, CancellationToken ct = default);
        Task SetActiveAsync(long id, bool isActive, string? updatedBy = null, CancellationToken ct = default);
        Task DeleteAsync(long id, CancellationToken ct = default);
        Task<List<Dictionary<string, object?>>> PreviewAsync(DatasetDefinitionViewModel model, int maxRows = 10, CancellationToken ct = default);
        Task<List<string>> GetFilterOptionsAsync(string datasetKey, string fieldKey, Dictionary<string, object?>? parentFilters = null, CancellationToken ct = default);
    }

    public sealed class DatasetDefinitionServiceException : Exception
    {
        public DatasetDefinitionServiceException(string message, int statusCode = 400, Exception? innerException = null)
            : base(message, innerException)
        {
            StatusCode = statusCode;
        }

        public int StatusCode { get; }
    }
}
