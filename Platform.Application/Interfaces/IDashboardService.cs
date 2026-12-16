using Platform.Application.DTOs;
using Platform.Application.DTOs.Dashboard;
using Platform.Application.DTOs.DynamicDashboard;
using Platform.Shared.Models;

namespace Platform.Application.Interfaces
{
    public interface IDashboardService
    {
        Task<Result<DashboardStatsDto>> GetDashboardStatsAsync();
        Task<PaginatedResult<BeneficiaryDetailListItem>> GetApplicationsAsync(ApplicationFilter filters);
        Task<Result<object>> GetAnalyticsAsync(ApplicationFilter filter);
        Task<Result<object>> GetDistrictDataEntryProgressAsync(ApplicationFilter filter);
        Task<Result<object>> GetCaregiverDataAsync(ApplicationFilter filter);
        Task<Result<object>> GetPensionEnrollmentDataAsync(ApplicationFilter filter);
        Task<Result<object>> GetServiceUtilizationDataAsync(ApplicationFilter filter);
        Task<Result<object>> GetDisabilityDataAsync(ApplicationFilter filter);
        Task<Result<List<ApplicationExportDto>>> ExportDataAsync(ApplicationFilter filter);
    }
}
