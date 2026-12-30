using ATOGRegistration.Workflow.Models.Dtos.Adapters;

namespace ATOGRegistration.Workflow.Interfaces.Adapters
{
    /// <summary>Implemented by the host: users, roles, permissions and zone mappings.</summary>
    public interface IWorkflowDirectory
    {
        Task<bool> CanActAsync(string userId, AssignmentRule rule, ZoneRef zone, CancellationToken cancellationToken = default);

        Task<IReadOnlyList<WorkflowUser>> FindEligibleUsersAsync(AssignmentRule rule, ZoneRef zone, CancellationToken cancellationToken = default);

        /// <summary>Roles, permission keys and zone mappings of a user, used to build the claimable-task inbox.</summary>
        Task<WorkflowUserAccess> GetUserAccessAsync(string userId, CancellationToken cancellationToken = default);

        Task<WorkflowUser?> GetUserAsync(string userId, CancellationToken cancellationToken = default);

        Task<IReadOnlyList<WorkflowUser>> SearchUsersAsync(string term, int take = 20, CancellationToken cancellationToken = default);

        Task<IReadOnlyList<LookupItem>> GetRolesAsync(CancellationToken cancellationToken = default);

        Task<IReadOnlyList<LookupItem>> GetPermissionsAsync(CancellationToken cancellationToken = default);
    }
}
