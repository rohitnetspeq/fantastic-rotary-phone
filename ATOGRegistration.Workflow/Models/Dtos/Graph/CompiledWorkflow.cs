using ATOGRegistration.Workflow.Models.Constants;

namespace ATOGRegistration.Workflow.Models.Dtos.Graph
{
    /// <summary>A parsed, indexed workflow graph. Cached per definition id (published versions never change).</summary>
    public class CompiledWorkflow
    {
        private readonly Dictionary<string, WorkflowNode> _nodes;
        private readonly Dictionary<(string From, string Output), string> _targets;

        public Guid DefinitionId { get; }
        public string Code { get; }
        public int Version { get; }
        public WorkflowGraph Graph { get; }
        public WorkflowNode? Trigger { get; }

        public CompiledWorkflow(Guid definitionId, string code, int version, WorkflowGraph graph)
        {
            DefinitionId = definitionId;
            Code = code;
            Version = version;
            Graph = graph;

            // First occurrence wins; the validator reports duplicates
            _nodes = graph.Nodes
                .Where(n => !string.IsNullOrEmpty(n.Id))
                .GroupBy(n => n.Id)
                .ToDictionary(g => g.Key, g => g.First());

            _targets = graph.Connections
                .Where(c => !string.IsNullOrEmpty(c.From) && !string.IsNullOrEmpty(c.Output))
                .GroupBy(c => (c.From, c.Output))
                .ToDictionary(g => g.Key, g => g.First().To);

            Trigger = graph.Nodes.FirstOrDefault(n => n.Type == NodeTypes.ApplicationSubmitted);
        }

        public IReadOnlyCollection<WorkflowNode> Nodes => _nodes.Values;

        public WorkflowNode? FindNode(string? nodeId) =>
            nodeId != null && _nodes.TryGetValue(nodeId, out var node) ? node : null;

        public WorkflowNode GetNode(string nodeId) =>
            FindNode(nodeId) ?? throw new WorkflowException(WorkflowErrorCode.InvalidState, $"Step '{nodeId}' does not exist in workflow {Code} v{Version}.");

        public string? FindTarget(string fromNodeId, string output) =>
            _targets.TryGetValue((fromNodeId, output), out var to) ? to : null;

        public IEnumerable<WorkflowConnection> Outgoing(string nodeId) =>
            Graph.Connections.Where(c => c.From == nodeId);

        public IEnumerable<WorkflowConnection> Incoming(string nodeId) =>
            Graph.Connections.Where(c => c.To == nodeId);
    }
}
