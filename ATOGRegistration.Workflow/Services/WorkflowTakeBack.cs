using Microsoft.EntityFrameworkCore;
using ATOGRegistration.Workflow.Interfaces.Adapters;
using ATOGRegistration.Workflow.Models.Constants;
using ATOGRegistration.Workflow.Models.Dtos.Adapters;
using ATOGRegistration.Workflow.Models.Dtos.Graph;
using ATOGRegistration.Workflow.Models.Dtos.Runtime;
using ATOGRegistration.Workflow.Models.Entities;
using ATOGRegistration.Workflow.Models.Enums;
using ATOGRegistration.Workflow.Services.Directory;

namespace ATOGRegistration.Workflow.Services
{
    /// <summary>
    /// A supervisor taking an application back from the officer of a lower step to their own step (ReviewParams.TakeBack).
    /// Shared by the engine (take back) and the query service (offer the button).
    /// </summary>
    internal static class WorkflowTakeBack
    {
        /// <summary>The step's take-back setting; null when it is not an officer step or nobody may take it back.</summary>
        public static TakeBackParams? SettingsOf(WorkflowNode? node) =>
            node?.Type == NodeTypes.Review ? WorkflowJson.ReadParams<ReviewParams>(node.Params).TakeBack : null;

        /// <summary>
        /// The officer step it comes back to: the setting's step, else the officer step that sent it here (the last
        /// officer task completed at another step, forward or back). Null when there is none, or it is this step.
        /// </summary>
        public static async Task<WorkflowNode?> TargetAsync(CompiledWorkflow workflow, IQueryable<utblWfTask> tasks, utblWfInstance instance, WorkflowNode node,
            TakeBackParams settings, CancellationToken cancellationToken)
        {
            var id = settings.TargetNodeId;
            if (string.IsNullOrWhiteSpace(id))
                id = await tasks
                    .Where(t => t.InstanceId == instance.Id && t.TaskType == WfTaskType.Official && t.Status == WfTaskStatus.Completed && t.NodeId != node.Id)
                    .OrderByDescending(t => t.CompletedOn)
                    .Select(t => t.NodeId)
                    .FirstOrDefaultAsync(cancellationToken);
            var target = string.IsNullOrWhiteSpace(id) ? null : workflow.FindNode(id);
            return target is { Type: NodeTypes.Review } && target.Id != node.Id ? target : null;
        }

        /// <summary>
        /// The user matches the setting (as for reassign), does not have the application already, and works at the step
        /// it comes back to: as that step was assigned the last time, or by its settings when it was never reached.
        /// </summary>
        public static async Task<bool> CanTakeBackAsync(PostingAwareDirectory directory, IQueryable<utblWfTask> tasks, string? userId, TakeBackParams settings,
            utblWfTask task, WorkflowNode target, utblWfInstance instance, CancellationToken cancellationToken)
        {
            if (string.IsNullOrEmpty(userId) || WorkflowReassign.HolderOf(task) == userId)
                return false;
            if (!await WorkflowReassign.CanReassignAsync(directory, userId, settings, task, cancellationToken))
                return false;

            var earlier = await tasks
                .Where(t => t.InstanceId == instance.Id && t.NodeId == target.Id && t.TaskType == WfTaskType.Official)
                .OrderByDescending(t => t.CreatedOn)
                .FirstOrDefaultAsync(cancellationToken);
            if (earlier != null)
                return await directory.CanActAsync(userId, WorkflowEngine.RuleFromTask(earlier), WorkflowEngine.ZoneFromTask(earlier), cancellationToken);

            var assign = WorkflowJson.ReadParams<ReviewParams>(target.Params).Assign;
            var rule = await directory.Jurisdictions.AtLevelAsync(new AssignmentRule
            {
                Roles = assign.Roles,
                PermissionKey = string.IsNullOrWhiteSpace(assign.Permission) ? null : assign.Permission,
                UserId = assign.By == AssignBy.User ? assign.UserId : null,
                ZoneLevel = assign.ZoneLevel
            }, assign.JurisdictionLevel, cancellationToken);
            return await directory.CanActAsync(userId, rule, await directory.Jurisdictions.InstanceZoneAsync(instance, cancellationToken), cancellationToken);
        }
    }
}
