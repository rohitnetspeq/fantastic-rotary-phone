using ATOGRegistration.Workflow.Models.Dtos.Adapters;
using ATOGRegistration.Workflow.Models.Dtos.Graph;
using ATOGRegistration.Workflow.Models.Dtos.Runtime;
using ATOGRegistration.Workflow.Models.Entities;
using ATOGRegistration.Workflow.Models.Enums;

namespace ATOGRegistration.Workflow.Interfaces
{
    /// <summary>What a step handler can see and do while the application enters its step.</summary>
    public interface INodeExecutionContext
    {
        utblWfInstance Instance { get; }
        WorkflowNode Node { get; }
        CompiledWorkflow Workflow { get; }
        WorkflowState State { get; }
        WorkflowActor Actor { get; }

        /// <summary>The button taken in this operation (its label) and the remarks given with it; null when the system moved it.</summary>
        string? ActionLabel => null;
        string? Remarks => null;

        /// <summary>For a workflow notification on an event: the officer who had the application before (reassigned, taken back…).</summary>
        string? PreviousOfficerId => null;

        /// <summary>Officer who should get the task back when re-entering a step through a return.</summary>
        string? PreferredAssigneeId { get; }

        T GetParams<T>() where T : new();

        Task<WorkflowSubject?> GetSubjectAsync();

        Task<bool> EvaluateAsync(ConditionExpression condition);

        /// <summary>A value conditions can read, e.g. "data.noticeIssuedOn" or "subject.PublishedOn"; null when absent.</summary>
        Task<System.Text.Json.JsonElement?> ResolveAsync(string path);

        Task<utblWfTask> CreateTaskAsync(TaskSpec spec);

        void EnqueueOutbox(string eventType, object payload);

        /// <summary>Queues field updates for the application record; written with the status in the same transaction.</summary>
        Task SetFieldsAsync(IEnumerable<FieldUpdate> updates);
    }

    public class TaskSpec
    {
        public WfTaskType TaskType { get; set; } = WfTaskType.Official;

        /// <summary>Assignment rule for official steps; ignored for applicant tasks.</summary>
        public AssignmentParams? Assign { get; set; }

        public int? SlaHours { get; set; }
        public string? ReturnedFieldsJson { get; set; }

        /// <summary>External tasks: assigned to the applicant (their action) or to nobody (the web application reports it).</summary>
        public bool AssignToApplicant { get; set; } = true;

        /// <summary>A Waiting Period's task: moves on by itself at <see cref="ElapsesOn"/> (null = start date not known yet).</summary>
        public bool IsTimer { get; set; }
        public DateTime? ElapsesOn { get; set; }
    }
}
