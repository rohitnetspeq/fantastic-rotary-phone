using ATOGRegistration.DynamicDashboard.Contracts.DTOs.DynamicReport;
using ATOGRegistration.DynamicDashboard.Contracts.ViewModels.Report;

namespace ATOGRegistration.DynamicDashboard.Services.Interfaces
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