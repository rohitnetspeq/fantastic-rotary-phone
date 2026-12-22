using Microsoft.EntityFrameworkCore;
using ATOGRegistration.Workflow.Interfaces.Adapters;
using ATOGRegistration.Workflow.Models.Constants;
using ATOGRegistration.Workflow.Models.Dtos.Adapters;
using ATOGRegistration.Workflow.Models.Dtos.Graph;
using ATOGRegistration.Workflow.Models.Entities;
using ATOGRegistration.Workflow.Models.Enums;
using ATOGRegistration.Workflow.Services.Directory;

namespace ATOGRegistration.Workflow.Services
{
    /// <summary>
    /// Reassigning an application waiting at an officer step (ReviewParams.Reassign). Shared by the engine (reassign)
    /// and the query service (offer the button, list the officers).
    /// </summary>
    internal static class WorkflowReassign
    {
        /// <summary>The open officer task of an instance (pulled or in the pool); null when none is open.</summary>
        public static Task<utblWfTask?> FindTaskAsync(IQueryable<utblWfTask> tasks, Guid instanceId, CancellationToken cancellationToken) =>
            tasks.Where(t => t.InstanceId == instanceId && t.TaskType == WfTaskType.Official
                    && (t.Status == WfTaskStatus.Pending || t.Status == WfTaskStatus.Claimed))
                .OrderBy(t => t.CreatedOn)
                .FirstOrDefaultAsync(cancellationToken);

        /// <summary>The step's reassign setting; null when it is not an officer step or nobody may reassign there.</summary>
        public static ReassignParams? SettingsOf(WorkflowNode? node) =>
            node?.Type == NodeTypes.Review ? WorkflowJson.ReadParams<ReviewParams>(node.Params).Reassign : null;

        /// <summary>The officer who has the application now (pulled or assigned); null while it waits in the pool.</summary>
        public static string? HolderOf(utblWfTask task) => task.ClaimedById ?? task.AssignedToId;

        /// <summary>The setting as a rule: one user, or role / permission at its jurisdiction level.</summary>
        public static async Task<AssignmentRule> RuleAsync(PostingAwareDirectory directory, ReassignParams settings, CancellationToken cancellationToken) =>
            settings.By switch
            {
                TransferTargets.User => new AssignmentRule { UserId = settings.UserId },
                TransferTargets.Permission => await directory.Jurisdictions.AtLevelAsync(
                    new AssignmentRule { PermissionKey = settings.Permission, ZoneLevel = settings.ZoneLevel }, settings.JurisdictionLevel, cancellationToken),
                _ => await directory.Jurisdictions.AtLevelAsync(
                    new AssignmentRule { Roles = settings.Roles, ZoneLevel = settings.ZoneLevel }, settings.JurisdictionLevel, cancellationToken)
            };

        /// <summary>The task's zone with every value of its application, so a setting at any level is checked.</summary>
        public static async Task<ZoneRef> ZoneAsync(PostingAwareDirectory directory, utblWfTask task, CancellationToken cancellationToken)
        {
            var zone = WorkflowEngine.ZoneFromTask(task);
            foreach (var (levelId, valueId) in await directory.Jurisdictions.InstanceValuesAsync(task.InstanceId, cancellationToken))
                zone.Values[levelId] = valueId;
            return zone;
        }

        /// <summary>
        /// The user matches the step's reassign setting in the application's zone. An unfinished setting (no role,
        /// permission or user) allows nobody.
        /// </summary>
        public static async Task<bool> CanReassignAsync(PostingAwareDirectory directory, string? userId, ReassignParams settings, utblWfTask task,
            CancellationToken cancellationToken)
        {
            if (string.IsNullOrEmpty(userId))
                return false;

            var rule = await RuleAsync(directory, settings, cancellationToken);
            if (string.IsNullOrEmpty(rule.UserId) && string.IsNullOrWhiteSpace(rule.PermissionKey) && rule.Roles.Count == 0)
                return false;

            return await directory.CanActAsync(userId, rule, await ZoneAsync(directory, task, cancellationToken), cancellationToken);
        }
    }
}
