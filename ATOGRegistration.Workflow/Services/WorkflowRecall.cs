using ATOGRegistration.Workflow.Interfaces.Adapters;
using ATOGRegistration.Workflow.Models.Constants;
using ATOGRegistration.Workflow.Models.Dtos.Adapters;
using ATOGRegistration.Workflow.Models.Dtos.Graph;
using ATOGRegistration.Workflow.Models.Dtos.Runtime;
using ATOGRegistration.Workflow.Models.Entities;
using ATOGRegistration.Workflow.Services.Directory;

namespace ATOGRegistration.Workflow.Services
{
    /// <summary>The officer step an application with the applicant can be taken back to (undo a return or hold).</summary>
    internal sealed record RecallTarget(string NodeId, string? UserId, int StackIndex);

    /// <summary>Shared by the engine (take back) and the query service (offer the button).</summary>
    internal static class WorkflowRecall
    {
        /// <summary>
        /// Dynamic return/hold: the step and officer that returned it. Applicant Action step: the officer step before it
        /// (top of the return stack). Null when there is nothing to go back to.
        /// </summary>
        public static RecallTarget? Find(CompiledWorkflow workflow, WorkflowState state, utblWfTask applicantTask)
        {
            if (state.ApplicantReturn != null)
                return new RecallTarget(state.ApplicantReturn.NodeId, state.ApplicantReturn.UserId, -1);

            if (workflow.FindNode(applicantTask.NodeId)?.Type != NodeTypes.ApplicantAction || state.ReturnStack.Count == 0)
                return null;

            var index = state.ReturnStack.Count - 1;
            var entry = state.ReturnStack[index];
            return workflow.FindNode(entry.NodeId) == null ? null : new RecallTarget(entry.NodeId, entry.UserId, index);
        }

        /// <summary>The officer who sent it, or anyone eligible for that step's assignment.</summary>
        public static async Task<bool> CanRecallAsync(PostingAwareDirectory directory, string userId, RecallTarget target,
            CompiledWorkflow workflow, utblWfInstance instance, CancellationToken cancellationToken)
        {
            if (string.IsNullOrEmpty(userId))
                return false;
            if (target.UserId == userId)
                return true;

            var node = workflow.FindNode(target.NodeId);
            var assign = node?.Type switch
            {
                NodeTypes.Review => WorkflowJson.ReadParams<ReviewParams>(node.Params).Assign,
                NodeTypes.GenerateDocument => WorkflowJson.ReadParams<GenerateDocumentParams>(node.Params).Assign,
                _ => null
            };
            if (assign == null)
                return false;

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
