using ATOGRegistration.DynamicDashboard.Contracts;
using ATOGRegistration.DynamicDashboard.Contracts.DTOs.DynamicReport;
using ATOGRegistration.DynamicDashboard.Contracts.Response;
using ATOGRegistration.DynamicDashboard.Contracts.ViewModels.Report;

namespace ATOGRegistration.DynamicDashboard.UI.Services.Abstractions
{
    public interface IReportApiClient
    {
        // Report administration
        Task<ApiResponseDto<List<ReportDefinitionViewModel>>?> GetAllAsync(CancellationToken cancellationToken = default);
        Task<ApiResponseDto<PaginatedResult<ReportDefinitionViewModel>>?> GetPagedAsync(FilterQuery query, CancellationToken cancellationToken = default);
        Task<ApiResponseDto<ReportDefinitionViewModel>?> GetByIdAsync(long id, CancellationToken cancellationToken = default);
        Task<ApiResponseDto<long>?> SaveAsync(ReportDefinitionViewModel model, CancellationToken cancellationToken = default);
        Task<ApiResponseDto<bool>?> SetActiveAsync(long reportID, bool isActive, CancellationToken cancellationToken = default);
        Task<ApiResponseDto<IEnumerable<DataSourceDescriptor>>?> GetDatasetsAsync(CancellationToken cancellationToken = default);
        // Report retrieval
        Task<ApiResponseDto<ReportViewModel>?> GetReportAsync(long reportID, CancellationToken cancellationToken = default);
        Task<ApiResponseDto<List<ReportMetadata>>?> GetAccessibleReportsAsync(CancellationToken cancellationToken = default);
        Task<ApiResponseDto<MatrixReportOutputResult>?> ExecuteReportsAsync(long reportID, MatrixExecutionRequest? request = null, CancellationToken cancellationToken = default);
        Task<ApiResponseDto<MatrixReportOutputResult>?> PreviewReportAsync(ReportPreviewRequest request, CancellationToken cancellationToken = default);
    }
}
