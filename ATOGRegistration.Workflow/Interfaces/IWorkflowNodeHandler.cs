using ATOGRegistration.Workflow.Models.Dtos.Definitions;
using ATOGRegistration.Workflow.Models.Dtos.Graph;
using ATOGRegistration.Workflow.Models.Enums;

namespace ATOGRegistration.Workflow.Interfaces
{
    /// <summary>
    /// A step type. Register implementations in DI (services.AddWorkflowNodeHandler&lt;T&gt;()) to make them
    /// available to the engine, the validator and the designer palette.
    /// </summary>
    public interface IWorkflowNodeHandler
    {
        string NodeType { get; }

        NodeDescriptor Describe();

        /// <summary>Output handles that need a connection (wired actions and static outputs).</summary>
        IReadOnlyList<string> GetOutputs(WorkflowNode node);

        /// <summary>
        /// Output handles that may stay unconnected. An arrow from one leads only to Notify / Update Fields steps,
        /// which run as a side effect (e.g. after "Return to sender", or after an End).
        /// </summary>
        IReadOnlyList<string> GetOptionalOutputs(WorkflowNode node) => Array.Empty<string>();

        /// <summary>Buttons offered to the person working on this step's task. Empty for automatic steps.</summary>
        IReadOnlyList<ActionDefinition> GetActions(WorkflowNode node);

        IEnumerable<ValidationIssue> Validate(WorkflowNode node, CompiledWorkflow workflow);

        /// <summary>Called when the application enters the step.</summary>
        Task<NodeResult> EnterAsync(INodeExecutionContext context);
    }

    public enum NodeResultKind
    {
        /// <summary>Stop and wait for a person (a task was created).</summary>
        Wait,
        /// <summary>Move on immediately through the given output.</summary>
        Continue,
        /// <summary>The workflow is finished.</summary>
        End
    }

    public sealed class NodeResult
    {
        public NodeResultKind Kind { get; private init; }
        public string? Output { get; private init; }
        public WfStatus Status { get; private init; }

        public static NodeResult Wait(WfStatus status) => new() { Kind = NodeResultKind.Wait, Status = status };

        public static NodeResult Continue(string output) => new() { Kind = NodeResultKind.Continue, Output = output };

        public static NodeResult End(WfStatus outcome) => new() { Kind = NodeResultKind.End, Status = outcome };
    }
}
