using ATOGRegistration.Application.DTOs;
using ATOGRegistration.Shared.Models;

namespace ATOGRegistration.Application.Interfaces
{
    public interface IFormBuilderService
    {
        Task<Result> CreateAsync(CreateFormDefinitionDto model, string userId);
        Task<Result<FormDefinitionDto>> GetByIdAsync(string id);
        Task<Result<FormPaginatedResult<FormDefinitionDto>>> GetAllAsync(PagedRequest request);
        Task<Result<FormDefinitionDto>> UpdateAsync(string id, UpdateFormDefinitionDto request, string userId);
        Task<Result<bool>> DeleteAsync(string id, string userId);
        Task<Result<FormDefinitionDto>> PublishAsync(string id, string userId);
        Task<Result<FormDefinitionDto>> GetPublishedVersionAsync(string id);
        Task<Result<List<FormListItem>>> GetActiveAsync();
        Task<Result<FormDefinitionDto>> SaveSchemaAsync(string id, string schemaJson, string userId);
        #region Form Version
        Task<Result<List<FormDefinitionDto>>> GetVersionHistoryAsync(string id);
        Task<Result<FormVersionDto>> GetVersionByNumberAsync(string formId, int versionNumber);
        Task<Result<FormDefinitionDto>> RestoreVersionAsync(string formId, int versionNumber, string userId);
        Task<Result<VersionComparisonDto>> CompareVersionsAsync(string formId, int version1, int version2);
        #endregion



    }
}
