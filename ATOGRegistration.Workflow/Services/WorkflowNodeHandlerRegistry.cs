using ATOGRegistration.Workflow.Interfaces;
using ATOGRegistration.Workflow.Models.Dtos;

namespace ATOGRegistration.Workflow.Services
{
    /// <summary>Looks up step handlers by node type. Host-registered handlers override built-ins with the same type.</summary>
    public class WorkflowNodeHandlerRegistry
    {
        private readonly Dictionary<string, IWorkflowNodeHandler> _handlers;

        public WorkflowNodeHandlerRegistry(IEnumerable<IWorkflowNodeHandler> handlers)
        {
            _handlers = new Dictionary<string, IWorkflowNodeHandler>(StringComparer.Ordinal);
            foreach (var handler in handlers)
                _handlers[handler.NodeType] = handler; // last registration wins
        }

        public IReadOnlyCollection<IWorkflowNodeHandler> All => _handlers.Values;

        public IWorkflowNodeHandler? Find(string nodeType) =>
            _handlers.TryGetValue(nodeType, out var handler) ? handler : null;

        public IWorkflowNodeHandler Get(string nodeType) =>
            Find(nodeType) ?? throw new WorkflowException(WorkflowErrorCode.InvalidState, $"No handler is registered for step type '{nodeType}'.");
    }
}
