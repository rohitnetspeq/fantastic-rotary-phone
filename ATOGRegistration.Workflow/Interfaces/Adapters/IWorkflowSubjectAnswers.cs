using ATOGRegistration.Workflow.Models.Dtos.Adapters;
using ATOGRegistration.Workflow.Models.Dtos.Runtime;
using System.Data.Common;

namespace ATOGRegistration.Workflow.Interfaces.Adapters
{
    /// <summary>
    /// Optional, implemented by the host: writes answers of the application's form (the questions of the workflow's
    /// "Form for field lists") when steps and actions set fields named "data.&lt;question&gt;".
    /// </summary>
    public interface IWorkflowSubjectAnswers
    {
        /// <summary>
        /// Sets the answers (Field = the question name, without "data.") in the application's latest form data, through
        /// the engine's connection/transaction when one is given, so they commit or roll back with the workflow change.
        /// Null clears the answer. Dates arrive as DateTime. <paramref name="actor"/> is who acted (System for the
        /// background worker), for the host's own audit.
        /// </summary>
        Task ApplyAnswersAsync(string subjectId, IReadOnlyList<SubjectFieldValue> values, WorkflowActor actor, DbTransaction? transaction,
            CancellationToken cancellationToken = default);
    }
}
