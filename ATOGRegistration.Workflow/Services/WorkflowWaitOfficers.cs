using ATOGRegistration.Workflow.Models.Constants;
using ATOGRegistration.Workflow.Models.Dtos.Adapters;
using ATOGRegistration.Workflow.Models.Dtos.Graph;
using ATOGRegistration.Workflow.Models.Entities;
using ATOGRegistration.Workflow.Models.Enums;
using ATOGRegistration.Workflow.Services.Directory;

namespace ATOGRegistration.Workflow.Services
{
    /// <summary>
    /// Officer "stay" buttons of a Wait for Event step (WaitForEventParams.OfficerActions): offered to the officers with
    /// its roles, covering the application at its level, while the application waits there (the applicant's own part,
    /// e.g. paying, is unchanged). Shared by the engine and the queries.
    /// </summary>
    internal static class WorkflowWaitOfficers
    {
        public static IReadOnlyList<ActionDefinition> Actions(WorkflowNode node) =>
            node.Type == NodeTypes.WaitForEvent ? WorkflowJson.ReadParams<WaitForEventParams>(node.Params).OfficerActions : Array.Empty<ActionDefinition>();

        /// <summary>Whether the user is one of the step's officers for this application.</summary>
        public static async Task<bool> CanActAsync(PostingAwareDirectory directory, WorkflowNode node, utblWfInstance instance,
            Dictionary<int, long> values, string userId, CancellationToken cancellationToken)
        {
            if (node.Type != NodeTypes.WaitForEvent || string.IsNullOrEmpty(userId) || userId == instance.ApplicantUserId)
                return false;
            var settings = WorkflowJson.ReadParams<WaitForEventParams>(node.Params);
            var roles = settings.OfficerRoles.Where(r => !string.IsNullOrWhiteSpace(r)).ToList();
            if (settings.OfficerActions.Count == 0 || roles.Count == 0)
                return false;

            var levelId = string.IsNullOrWhiteSpace(settings.OfficerLevel) ? null
                : await directory.Jurisdictions.LevelIdAsync(settings.OfficerLevel, WfZoneLevel.State, cancellationToken);
            var zone = WorkflowEngine.ZoneFromInstance(instance);
            zone.Values = values;
            return await directory.CanActAsync(userId, new AssignmentRule { Roles = roles, JurisdictionLevelId = levelId }, zone, cancellationToken);
        }
    }
}
