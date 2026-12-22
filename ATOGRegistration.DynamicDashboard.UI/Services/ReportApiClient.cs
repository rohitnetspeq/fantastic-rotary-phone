using ATOGRegistration.DynamicDashboard.Contracts;
using ATOGRegistration.DynamicDashboard.Contracts.DTOs.DynamicReport;
using ATOGRegistration.DynamicDashboard.Contracts.Response;
using ATOGRegistration.DynamicDashboard.Contracts.ViewModels.Report;
using ATOGRegistration.DynamicDashboard.UI.Services.Abstractions;
using ATOGRegistration.Http.Abstractions;

namespace ATOGRegistration.DynamicDashboard.UI.Services
{
    internal sealed class ReportApiClient : IReportApiClient
    {
        private const string AdminBaseUrl = "api/admin/reports";
        private const string BaseUrl = "api/reports";

        private readonly IHttpService _httpService;

        public ReportApiClient(IHttpService httpService)
        {
            _httpService = httpService;
        }

        public Task<ApiResponseDto<List<ReportDefinitionViewModel>>?> GetAllAsync(CancellationToken cancellationToken = default)
        {
            return _httpService.GetAsync<ApiResponseDto<List<ReportDefinitionViewModel>>>(AdminBaseUrl, cancellationToken);
        }

        public Task<ApiResponseDto<PaginatedResult<ReportDefinitionViewModel>>?> GetPagedAsync(FilterQuery query, CancellationToken cancellationToken = default)
        {
            var url = ApiQueryStringBuilder.AddFilterQuery($"{AdminBaseUrl}/paged", query);

            return _httpService.GetAsync<ApiResponseDto<PaginatedResult<ReportDefinitionViewModel>>>(url, cancellationToken);
        }

        public Task<ApiResponseDto<ReportDefinitionViewModel>?> GetByIdAsync(long id, CancellationToken cancellationToken = default)
        {
            return _httpService.GetAsync<ApiResponseDto<ReportDefinitionViewModel>>($"{AdminBaseUrl}/{id}", cancellationToken);
        }

        public Task<ApiResponseDto<long>?> SaveAsync(ReportDefinitionViewModel model, CancellationToken cancellationToken = default)
        {
            return _httpService.PostAsync<ApiResponseDto<long>>($"{AdminBaseUrl}/save", model, cancellationToken);
        }

        public Task<ApiResponseDto<bool>?> SetActiveAsync(long reportID, bool isActive, CancellationToken cancellationToken = default)
        {
            return _httpService.PostAsync<ApiResponseDto<bool>>($"{AdminBaseUrl}/{reportID}/active?isActive={isActive}",
                new { IsActive = isActive },
                cancellationToken);
        }

        public Task<ApiResponseDto<IEnumerable<DataSourceDescriptor>>?> GetDatasetsAsync(CancellationToken cancellationToken = default)
        {
            return _httpService.GetAsync<ApiResponseDto<IEnumerable<DataSourceDescriptor>>>($"{AdminBaseUrl}/datasets", cancellationToken);
        }

        public Task<ApiResponseDto<ReportViewModel>?> GetReportAsync(long reportID, CancellationToken cancellationToken = default)
        {
            return _httpService.GetAsync<ApiResponseDto<ReportViewModel>>($"{BaseUrl}/{reportID}", cancellationToken);
        }

        public Task<ApiResponseDto<List<ReportMetadata>>?> GetAccessibleReportsAsync(CancellationToken cancellationToken = default)
        {
            return _httpService.GetAsync<ApiResponseDto<List<ReportMetadata>>>(BaseUrl, cancellationToken);
        }

        public Task<ApiResponseDto<MatrixReportOutputResult>?> ExecuteReportsAsync(long reportID, MatrixExecutionRequest? request = null, CancellationToken cancellationToken = default)
        {
            return _httpService.PostAsync<ApiResponseDto<MatrixReportOutputResult>>($"{BaseUrl}/{reportID}/execute", request!, cancellationToken);
        }

        public Task<ApiResponseDto<MatrixReportOutputResult>?> PreviewReportAsync(ReportPreviewRequest request, CancellationToken cancellationToken = default)
        {
            return _httpService.PostAsync<ApiResponseDto<MatrixReportOutputResult>>($"{AdminBaseUrl}/Preview", request!, cancellationToken);
        }
    }
}
