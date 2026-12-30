using ATOGRegistration.Workflow.Models.Dtos.Adapters;
using System.Data.Common;

namespace ATOGRegistration.Workflow.Interfaces.Adapters
{
    /// <summary>
    /// Optional, implemented by the host (or the built-in AddWorkflowSubjectTable): the fields (columns) of its
    /// application record that workflow steps and actions may set, e.g. IsPaid, ValidTill, IsApproved.
    /// </summary>
    public interface IWorkflowSubjectFields
    {
        /// <summary>Every field, settable or not; read-only ones say why (auto-generated, managed by the workflow…).</summary>
        Task<IReadOnlyList<SubjectFieldInfo>> GetFieldsAsync(CancellationToken cancellationToken = default);

        /// <summary>
        /// Writes the values (converted to each field's type) through the engine's connection/transaction when one is
        /// given, so they commit or roll back with the workflow change. Throws WorkflowException for a field that cannot
        /// be set or a value that does not fit.
        /// </summary>
        Task ApplyAsync(string subjectId, IReadOnlyList<SubjectFieldValue> values, DbTransaction? transaction, CancellationToken cancellationToken = default);
    }
}
