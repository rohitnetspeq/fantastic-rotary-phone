using ATOGRegistration.DynamicDashboard.Contracts;
using ATOGRegistration.DynamicDashboard.Contracts.Response;
using ATOGRegistration.DynamicDashboard.Contracts.ViewModels.Report;

namespace ATOGRegistration.DynamicDashboard.Services.Interfaces
{
    public interface IReportDefinitionService
    {
        // Admin operations

        Task<IEnumerable<ReportDefinitionViewModel>> GetAllAsync(CancellationToken cancellationToken = default);

        Task<PaginatedResult<ReportDefinitionViewModel>> GetPagedAsync(FilterQuery query, CancellationToken cancellationToken = default);

        Task<ReportDefinitionViewModel?> GetByIDAsync(long reportID, CancellationToken cancellationToken = default);

        Task<long> SaveAsync(ReportDefinitionViewModel model, CancellationToken cancellationToken = default);

        Task<bool> SetActiveAsync(long reportID, bool isActive, CancellationToken cancellationToken = default);

        // User-facing operation

        Task<IEnumerable<ReportMetadata>> GetAccessibleReportsAsync(CancellationToken cancellationToken = default);
    }
}
