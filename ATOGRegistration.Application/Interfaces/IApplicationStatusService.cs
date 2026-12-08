using ATOGRegistration.Application.DTOs;
using ATOGRegistration.Shared.Models;

namespace ATOGRegistration.Application.Interfaces
{
    /// <summary>
    /// Statuses shown to users. They live in the workflow's status catalog (utblWfStatuses); this service edits the
    /// shared ones for Masters → Application Statuses and resolves what an application shows.
    /// Per-service statuses are managed under Admin → Workflows → Statuses.
    /// </summary>
    public interface IApplicationStatusService
    {
        /// <summary>Built-in and shared statuses (per-service ones are left out).</summary>
        Task<IReadOnlyList<ApplicationStatusDto>> GetAllAsync(bool activeOnly = false);

        Task<Result<ApplicationStatusDto>> GetByIdAsync(int id);

        /// <summary>Creates or updates a shared status. Built-in statuses keep their category; only name, colour and order change.</summary>
        Task<Result> SaveAsync(ApplicationStatusDto request, string userId);

        /// <summary>Custom statuses only, and only while no application or workflow uses them.</summary>
        Task<Result> DeleteAsync(int id);

        /// <summary>
        /// The entry to show for an application: the workflow status it stored (StatusDetailID) while that still fits its
        /// SDMIS status, otherwise the SDMIS status itself.
        /// </summary>
        Task<ApplicationStatusDisplayDto> ResolveAsync(int status, int? statusDetailId);
    }
}
