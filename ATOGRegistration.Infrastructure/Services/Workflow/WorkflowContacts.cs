using ATOGRegistration.Workflow.Interfaces.Adapters;
using ATOGRegistration.Workflow.Models.Dtos.Adapters;

namespace ATOGRegistration.Infrastructure.Services.Workflow
{
    /// <summary>Citizens' and VLEs' contacts for notifications: what Sikkim GO gave at their last sign-in (utblUserProfiles).</summary>
    public class WorkflowContacts : IWorkflowContacts
    {
        private readonly UserProfiles _profiles;

        public WorkflowContacts(UserProfiles profiles)
        {
            _profiles = profiles;
        }

        public async Task<WorkflowUser?> GetAsync(string userId, CancellationToken cancellationToken = default)
        {
            // The mobile is left out: Phone is only for one given instead of the account's, which the notifier looks up
            var profile = await _profiles.GetAsync(userId, cancellationToken);
            return profile == null ? null : new WorkflowUser { UserId = profile.UserId, DisplayName = profile.Name, Email = profile.Email };
        }
    }
}
