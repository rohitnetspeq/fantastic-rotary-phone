using ATOGRegistration.Application.DTOs;
using ATOGRegistration.Application.DTOs.Dashboard;
using ATOGRegistration.Application.DTOs.DynamicDashboard;
using ATOGRegistration.Shared.Models;

namespace ATOGRegistration.Application.Interfaces
{
    public interface IDashboardService
    {
        Task<Result<DashboardStatsDto>> GetDashboardStatsAsync(string userId);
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
