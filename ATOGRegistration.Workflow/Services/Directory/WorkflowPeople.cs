using ATOGRegistration.Workflow.Interfaces.Adapters;
using ATOGRegistration.Workflow.Models.Dtos.Adapters;

namespace ATOGRegistration.Workflow.Services.Directory
{
    /// <summary>
    /// A person to notify or send a code to: from the workflow directory (officers), else the host's contacts (citizens
    /// and VLEs, who are never synced), else their id alone, which channels keyed by id (the Sikkim GO app) still reach.
    /// For telling people only; whether someone may act is asked of <see cref="IWorkflowDirectory"/>.
    /// </summary>
    public class WorkflowPeople
    {
        private readonly IWorkflowDirectory _directory;
        private readonly IWorkflowContacts? _contacts;

        public WorkflowPeople(IWorkflowDirectory directory, IEnumerable<IWorkflowContacts> contacts)
        {
            _directory = directory;
            _contacts = contacts.LastOrDefault();
        }

        /// <summary>Null only without an id.</summary>
        public async Task<WorkflowUser?> GetAsync(string? userId, CancellationToken cancellationToken = default)
        {
            if (string.IsNullOrWhiteSpace(userId))
                return null;
            return await _directory.GetUserAsync(userId, cancellationToken)
                ?? (_contacts == null ? null : await _contacts.GetAsync(userId, cancellationToken))
                ?? new WorkflowUser { UserId = userId };
        }
    }
}
