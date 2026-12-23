using System.Text.Json;

namespace ATOGRegistration.Workflow.Models.Dtos.Graph
{
    /// <summary>The engine graph stored in utblWfDefinition.DefinitionJson.</summary>
    public class WorkflowGraph
    {
        public int SchemaVersion { get; set; } = 1;
        public string Code { get; set; } = string.Empty;
        public List<WorkflowNode> Nodes { get; set; } = new();
        public List<WorkflowConnection> Connections { get; set; } = new();

        /// <summary>
        /// The workflow's own notifications: messages sent on events that have no arrow to a Notify step (reassigned,
        /// taken back, recalled…) or on a kind of button at any step (every return to the applicant…).
        /// </summary>
        public List<WorkflowEventNotification> Notifications { get; set; } = new();
    }

    /// <summary>Messages sent when an event happens (see Constants.WorkflowEvents), optionally only at some steps.</summary>
    public class WorkflowEventNotification
    {
        /// <summary>Shown in the designer only.</summary>
        public string? Name { get; set; }

        /// <summary>Any of <see cref="Constants.WorkflowEvents"/>; sent when one of them happens.</summary>
        public List<string> Events { get; set; } = new();

        /// <summary>Only when it happens at these steps (the step acted on); empty: at any step.</summary>
        public List<string> NodeIds { get; set; } = new();

        /// <summary>The messages: each to its own people, by its own channels, with its own texts and DLT template.</summary>
        public List<NotifyMessage> Messages { get; set; } = new();

        /// <summary>Switched off without deleting it.</summary>
        public bool Disabled { get; set; }
    }

    public class WorkflowNode
    {
        public string Id { get; set; } = string.Empty;
        public string Type { get; set; } = string.Empty;
        public string Name { get; set; } = string.Empty;

        /// <summary>Step settings; each handler reads them into its own typed parameter class.</summary>
        public JsonElement? Params { get; set; }
    }

    public class WorkflowConnection
    {
        public string From { get; set; } = string.Empty;
        public string Output { get; set; } = string.Empty;
        public string To { get; set; } = string.Empty;
    }
}
