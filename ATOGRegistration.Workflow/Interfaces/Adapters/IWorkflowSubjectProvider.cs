using ATOGRegistration.Workflow.Models.Dtos.Adapters;
using System.Data.Common;

namespace ATOGRegistration.Workflow.Interfaces.Adapters
{
    /// <summary>Implemented by the host: gives the engine access to the records workflows run on.</summary>
    public interface IWorkflowSubjectProvider
    {
        Task<WorkflowSubject?> GetSubjectAsync(string subjectId, CancellationToken cancellationToken = default);

        /// <summary>
        /// Called inside the engine's transaction whenever status or stage changes.
        /// When <paramref name="transaction"/> is supplied the host must write through that connection/transaction
        /// so its status update commits or rolls back together with the workflow change.
        /// </summary>
        Task OnStatusChangedAsync(WorkflowStatusChange change, DbTransaction? transaction, CancellationToken cancellationToken = default);

        /// <summary>Unlocks only the given fields for applicant correction (empty list = whole form read-only).</summary>
        Task SetEditableFieldsAsync(string subjectId, IReadOnlyList<string> fieldNames, CancellationToken cancellationToken = default);
    }
}
