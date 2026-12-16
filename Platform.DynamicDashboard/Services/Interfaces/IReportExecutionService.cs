using Platform.DynamicDashboard.Contracts.DTOs.DynamicReport;
using Platform.DynamicDashboard.Contracts.ViewModels.Report;

namespace Platform.DynamicDashboard.Services.Interfaces
{
    public interface IReportExecutionService
    {
        Task<ReportViewModel?> GetReportAsync(long reportID, CancellationToken cancellationToken = default);

        Task<object> ExecuteReportAsync(
            long reportID,
            MatrixExecutionRequest? request = null,
            CancellationToken cancellationToken = default
        );

        Task<MatrixReportOutputResult> ExecuteMatrixReportAsync(
            long reportID,
            MatrixExecutionRequest? request = null,
            CancellationToken cancellationToken = default
        );

        Task<object> ExecutePreviewAsync(
            ReportPreviewRequest request,
            CancellationToken cancellationToken = default
        );
    }
}