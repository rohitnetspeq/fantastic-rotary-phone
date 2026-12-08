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
