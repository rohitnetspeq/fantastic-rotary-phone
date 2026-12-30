using ATOGRegistration.Workflow.Models.Dtos.Notifications;

namespace ATOGRegistration.Workflow.Interfaces.Adapters
{
    /// <summary>
    /// Optional host adapter: delivers workflow notifications (email, SMS, in-app…). The engine decides who is told
    /// what; the host decides how. Throw to have the notification retried later.
    /// </summary>
    public interface IWorkflowNotifier
    {
        Task SendAsync(WorkflowNotification notification, CancellationToken cancellationToken = default);
    }
}
