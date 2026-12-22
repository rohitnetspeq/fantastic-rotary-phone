using ATOGRegistration.Application.DTOs;
using ATOGRegistration.Application.Interfaces;
using ATOGRegistration.Domain.Enums;
using ATOGRegistration.Infrastructure.Services.Workflow;
using ATOGRegistration.Shared.Models;
using ATOGRegistration.Workflow.Interfaces;
using ATOGRegistration.Workflow.Models.Dtos.Statuses;
using ATOGRegistration.Workflow.Models.Enums;

namespace ATOGRegistration.Infrastructure.Services
{
    /// <summary>SDMIS view of the workflow status catalog (shared statuses) and the status shown for an application.</summary>
    public class ApplicationStatusService : IApplicationStatusService
    {
        private readonly IWorkflowStatusCatalog _catalog;

        public ApplicationStatusService(IWorkflowStatusCatalog catalog)
        {
            _catalog = catalog;
        }

        public async Task<IReadOnlyList<ApplicationStatusDto>> GetAllAsync(bool activeOnly = false) =>
            (await _catalog.ListAsync(activeOnly: activeOnly))
                .Where(s => s.ServiceId == null)
                .Select(ToDto)
                .ToList();

        public async Task<Result<ApplicationStatusDto>> GetByIdAsync(int id)
        {
            var result = await _catalog.GetAsync(id);
            return result.Success && result.Data!.ServiceId == null
                ? Result<ApplicationStatusDto>.Succeed(ToDto(result.Data))
                : Result<ApplicationStatusDto>.Fail("Status not found.");
        }

        public async Task<Result> SaveAsync(ApplicationStatusDto request, string userId)
        {
            var result = await _catalog.SaveAsync(new SaveWorkflowStatusRequest
            {
                Id = request.Id,
                Name = request.Name,
                Category = (WfStatus)request.Category,
                Color = request.Color,
                SortOrder = request.SortOrder,
                IsActive = request.IsActive
            }, userId);
            return result.Success ? Result.Succeed(result.Message) : Result.Fail(result.Message ?? "The status could not be saved.");
        }

        public async Task<Result> DeleteAsync(int id)
        {
            var result = await _catalog.DeleteAsync(id);
            return result.Success ? Result.Succeed(result.Message) : Result.Fail(result.Message ?? "The status could not be deleted.");
        }

        public async Task<ApplicationStatusDisplayDto> ResolveAsync(int status, int? statusDetailId)
        {
            if (statusDetailId.HasValue)
            {
                var stored = await _catalog.GetAsync(statusDetailId.Value);
                // A later change outside the workflow (legacy action) leaves a stale id behind: show the SDMIS status then
                if (stored.Success && (int)WorkflowSubjectProvider.MapStatus(stored.Data!.Category) == status)
                    return new ApplicationStatusDisplayDto { Id = stored.Data.Id, Name = stored.Data.Name, Color = stored.Data.Color };
            }

            var builtIn = (ApplicationStatus)status;
            return new ApplicationStatusDisplayDto { Id = status, Name = DefaultName(builtIn), Color = DefaultColor(builtIn) };
        }

        private static string DefaultName(ApplicationStatus status) => status switch
        {
            ApplicationStatus.PaymentPending => "Payment pending",
            _ => status.ToString()
        };

        private static string DefaultColor(ApplicationStatus status) => status switch
        {
            ApplicationStatus.PaymentPending => "info",
            ApplicationStatus.Submitted => "warning",
            ApplicationStatus.Returned or ApplicationStatus.Rejected => "danger",
            ApplicationStatus.Approved => "success",
            ApplicationStatus.Withdrawn => "dark",
            _ => "secondary"
        };

        private static ApplicationStatusDto ToDto(WorkflowStatusDto s) => new()
        {
            Id = s.Id,
            Name = s.Name,
            Category = (int)s.Category,
            CategoryName = s.CategoryName,
            Color = s.Color,
            SortOrder = s.SortOrder,
            IsSystem = s.IsSystem,
            IsActive = s.IsActive
        };
    }
}
