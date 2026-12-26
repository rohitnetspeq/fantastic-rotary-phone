using ATOGRegistration.Application.DTOs;
using ATOGRegistration.Application.DTOs.Dashboard;
using ATOGRegistration.Shared.Models;

namespace ATOGRegistration.Application.Interfaces
{
    public interface IApplicationService
    {
        Task<Result<ApplicationDto>> GetByIdAsync(string id);
        Task<Result<PaginatedResult<ApplicationListItemDto>>> GetAllAsync(PagedRequest request);
        Task<Result<PaginatedResult<ApplicationListItemDto>>> GetApplicationsListByUserAsync(string userId, PagedRequest request);
        Task<Result<PaginatedResult<ApplicationListItemDto>>> GetFilteredApplicationsListByUserAsync(string userId, ApplicationFilter filter);

        Task<Result<bool>> ProcessWorkflowActionAsync(ApplicationActionRequestDto request, string userId);
        Task<Result> AlterDeadStatusAsync(string applicationId, string userId);

        /// <summary>The licence and other documents issued for one application, as its row on the applications list shows them.</summary>
        Task<(ApplicationLicenceInfoDto? Licence, List<ApplicationDocumentInfoDto> Documents)> GetIssuedOutputsAsync(string applicationId, string userId);
    }
}
