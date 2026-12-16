using Platform.DynamicDashboard.Contracts;
using Platform.DynamicDashboard.Contracts.Response;
using Platform.DynamicDashboard.Contracts.ViewModels.Report;

namespace Platform.DynamicDashboard.Services.Interfaces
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
