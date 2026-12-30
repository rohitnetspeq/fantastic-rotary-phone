using ATOGRegistration.Workflow.Models.Dtos.Adapters;

namespace ATOGRegistration.Workflow.Interfaces.Adapters
{
    /// <summary>
    /// Optional host adapter: name and contacts of people the workflow directory does not hold (citizens, VLEs), so they
    /// can be notified. Never used to decide who may act: only the directory does.
    /// </summary>
    public interface IWorkflowContacts
    {
        Task<WorkflowUser?> GetAsync(string userId, CancellationToken cancellationToken = default);
    }
}
