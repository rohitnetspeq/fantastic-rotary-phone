using System.Text.Json.Nodes;

namespace ATOGRegistration.Workflow.Interfaces.Adapters
{
    /// <summary>
    /// Optional, implemented by the host: checks with an outside system a button asks for (ActionDefinition.ExternalCheck),
    /// e.g. the land records of the plot the applicant entered. The host configures each check (address, keys, the
    /// values it keeps); the workflow only runs it with the action and records what came back.
    /// </summary>
    public interface IWorkflowExternalChecks
    {
        /// <summary>The checks set up on this site (code, name), for the designer.</summary>
        IReadOnlyList<WorkflowExternalCheckInfo> List();

        Task<WorkflowExternalCheckResult> RunAsync(WorkflowExternalCheckContext context, CancellationToken cancellationToken = default);
    }

    public class WorkflowExternalCheckInfo
    {
        public string Code { get; set; } = string.Empty;
        public string Name { get; set; } = string.Empty;
    }

    public class WorkflowExternalCheckContext
    {
        public string Code { get; init; } = string.Empty;
        public string SubjectId { get; init; } = string.Empty;
        public string? SubjectNumber { get; init; }
        public string ServiceCode { get; init; } = string.Empty;
        public string? ActorId { get; init; }
    }

    public class WorkflowExternalCheckResult
    {
        /// <summary>The outside system answered and confirmed it (e.g. the record was found).</summary>
        public bool Ok { get; init; }

        /// <summary>What to tell the officer and record (e.g. "Record found" or why it failed).</summary>
        public string Message { get; init; } = string.Empty;

        /// <summary>The values kept (e.g. owner, area), readable as reports.check_&lt;code&gt;.* by later conditions.</summary>
        public JsonObject Values { get; init; } = new();

        public static WorkflowExternalCheckResult Fail(string message) => new() { Ok = false, Message = message };
    }
}
