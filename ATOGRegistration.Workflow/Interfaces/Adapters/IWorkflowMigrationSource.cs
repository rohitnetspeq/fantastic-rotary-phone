using ATOGRegistration.Workflow.Models.Dtos.Definitions;
using ATOGRegistration.Workflow.Models.Dtos.Migration;

namespace ATOGRegistration.Workflow.Interfaces.Adapters
{
    /// <summary>
    /// Optional host adapter: lists the service's existing records so they can be moved onto the workflow.
    /// Hosts without existing records need not implement it.
    /// </summary>
    public interface IWorkflowMigrationSource
    {
        /// <summary>Legacy statuses of the service's records, with counts.</summary>
        Task<IReadOnlyList<LegacyStatusInfo>> GetStatusesAsync(ServiceDto service, CancellationToken cancellationToken = default);

        /// <summary>
        /// Records with the given statuses ordered by SubjectId, after <see cref="LegacyRecordQuery.AfterSubjectId"/>
        /// (keyset paging: the ordering and the "after" comparison must agree).
        /// </summary>
        Task<IReadOnlyList<LegacyRecord>> GetRecordsAsync(ServiceDto service, LegacyRecordQuery query, CancellationToken cancellationToken = default);
    }
}
