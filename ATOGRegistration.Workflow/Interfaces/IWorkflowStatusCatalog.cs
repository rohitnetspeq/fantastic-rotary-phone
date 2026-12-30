using ATOGRegistration.Workflow.Models.Dtos;
using ATOGRegistration.Workflow.Models.Dtos.Statuses;
using ATOGRegistration.Workflow.Models.Enums;

namespace ATOGRegistration.Workflow.Interfaces
{
    /// <summary>
    /// Statuses shown to users. Every workflow status has a built-in entry (renamable, recolourable). Custom statuses
    /// belong to one workflow status and are either shared or for one service; steps and actions pick them by id.
    /// </summary>
    public interface IWorkflowStatusCatalog
    {
        /// <summary>All statuses (serviceId null), or the shared ones plus those of one service.</summary>
        Task<IReadOnlyList<WorkflowStatusDto>> ListAsync(Guid? serviceId = null, bool activeOnly = false, CancellationToken cancellationToken = default);

        Task<WorkflowResult<WorkflowStatusDto>> GetAsync(int id, CancellationToken cancellationToken = default);

        /// <summary>Creates or updates. Built-in statuses keep their workflow status and stay active.</summary>
        Task<WorkflowResult<WorkflowStatusDto>> SaveAsync(SaveWorkflowStatusRequest request, string? userId, CancellationToken cancellationToken = default);

        /// <summary>Custom statuses only, and only while no application or workflow uses them.</summary>
        Task<WorkflowResult> DeleteAsync(int id, CancellationToken cancellationToken = default);

        /// <summary>
        /// The status to show: <paramref name="customId"/> when it is active, has the same workflow status and is shared
        /// or belongs to <paramref name="serviceId"/>; otherwise the built-in entry of <paramref name="status"/>.
        /// </summary>
        Task<WorkflowStatusDisplay> ResolveAsync(WfStatus status, int? customId, Guid? serviceId, CancellationToken cancellationToken = default);

        /// <summary>The name and colour of a stored status id (e.g. utblWfInstances.StatusId); null when unknown.</summary>
        Task<WorkflowStatusDisplay?> FindAsync(int id, CancellationToken cancellationToken = default);
    }
}
