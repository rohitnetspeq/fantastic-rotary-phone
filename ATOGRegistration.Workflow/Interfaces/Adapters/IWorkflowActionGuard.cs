using ATOGRegistration.Workflow.Models.Dtos.Graph;

namespace ATOGRegistration.Workflow.Interfaces.Adapters
{
    /// <summary>
    /// Optional host adapters (any number): may refuse an officer's or applicant's action for reasons the workflow does
    /// not know about, e.g. a fee not settled (ActionDefinition.RequirePaidFees). Asked before the action is taken.
    /// </summary>
    public interface IWorkflowActionGuard
    {
        /// <summary>Null when the action may be taken, otherwise why not (shown to the user).</summary>
        Task<string?> CheckAsync(WorkflowActionGuardContext context, CancellationToken cancellationToken = default);
    }

    public class WorkflowActionGuardContext
    {
        public Guid InstanceId { get; init; }
        public string SubjectId { get; init; } = string.Empty;
        public string? SubjectNumber { get; init; }
        public string NodeId { get; init; } = string.Empty;
        public string? NodeName { get; init; }
        public ActionDefinition Action { get; init; } = new();
        public string? ActorId { get; init; }

        /// <summary>The fee the step's officer assesses (ReviewParams.FeeAssessment), if any.</summary>
        public FeeAssessmentSettings? FeeAssessment { get; init; }
    }
}
