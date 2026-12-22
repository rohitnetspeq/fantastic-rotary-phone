using ATOGRegistration.Workflow.Models.Dtos.Notifications;

namespace ATOGRegistration.Workflow.Interfaces
{
    /// <summary>
    /// Processes queued workflow events (outbox). The built-in handler turns them into notifications; hosts can
    /// register more (webhooks, integrations) with AddWorkflowEventHandler. Throw to retry with back-off.
    /// Handlers must tolerate the same event more than once (at-least-once delivery).
    /// </summary>
    public interface IWorkflowEventHandler
    {
        bool Handles(string eventType);

        Task HandleAsync(WorkflowOutboxEvent workflowEvent, CancellationToken cancellationToken = default);
    }
}
