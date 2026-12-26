using ATOGRegistration.Workflow.Models.Constants;
using ATOGRegistration.Workflow.Models.Dtos.Adapters;
using ATOGRegistration.Workflow.Models.Dtos.Graph;
using ATOGRegistration.Workflow.Models.Entities;
using ATOGRegistration.Workflow.Services.Directory;

namespace ATOGRegistration.Workflow.Services
{
    /// <summary>
    /// "The officer picks who acts next" (ActionDefinition.PickNextOfficer) on a wired or "send to step" button: the
    /// officer step it leads to, and who is eligible there (that step's own role, permission, jurisdiction and posting
    /// rule, for this application). Shared by the engine (checking the pick) and the queries (the dialog's list).
    /// </summary>
    internal static class WorkflowNextOfficer
    {
        /// <summary>Whether the button asks for the next officer: optional or required (hidden / null: no).</summary>
        public static bool Asks(ActionDefinition action) =>
            action.Kind is ActionKinds.Wired or ActionKinds.ChooseStep && action.PickNextOfficer is FieldModes.Optional or FieldModes.Required;

        /// <summary>
        /// The officer step the button leads to: its arrow (wired; past Notify / Update Fields steps on the way) or the
        /// chosen step (send to step). Null when that is not a review / generation step assigned by role or permission
        /// (nobody to pick from).
        /// </summary>
        public static WorkflowNode? TargetStep(CompiledWorkflow workflow, WorkflowNode node, ActionDefinition action, string? chosenNodeId)
        {
            var targetId = action.Kind == ActionKinds.ChooseStep ? chosenNodeId : workflow.FindStepAfter(workflow.FindTarget(node.Id, action.Key));
            var target = string.IsNullOrEmpty(targetId) ? null : workflow.FindNode(targetId);
            return target != null && AssignOf(target) is { } assign && PicksFrom(assign) ? target : null;
        }

        /// <summary>The step's assignment (review and generation steps).</summary>
        public static AssignmentParams? AssignOf(WorkflowNode node) => node.Type switch
        {
            NodeTypes.Review => WorkflowJson.ReadParams<ReviewParams>(node.Params).Assign,
            NodeTypes.GenerateDocument => WorkflowJson.ReadParams<GenerateDocumentParams>(node.Params).Assign,
            _ => null
        };

        /// <summary>Officers are picked from a group (role / permission), not from a fixed user or the previous officer.</summary>
        public static bool PicksFrom(AssignmentParams assign) => assign.By is AssignBy.Role or AssignBy.Permission;

        /// <summary>The step's rule for this application, as the engine assigns it (see WorkflowEngine.AssignAsync).</summary>
        public static async Task<(AssignmentRule Rule, ZoneRef Zone)> RuleAsync(PostingAwareDirectory directory, AssignmentParams assign,
            utblWfInstance instance, Dictionary<int, long> values, CancellationToken cancellationToken)
        {
            var units = await directory.Postings.ResolveUnitsAsync(assign, instance.ApplicantUserId, cancellationToken) ?? Array.Empty<int>();
            var levelId = await directory.Jurisdictions.LevelIdAsync(assign.JurisdictionLevel, assign.ZoneLevel, cancellationToken);
            if (levelId is > 0 && !await directory.Jurisdictions.UsesMappingsAsync(levelId.Value, cancellationToken))
                levelId = null;

            var rule = new AssignmentRule
            {
                Roles = assign.Roles,
                PermissionKey = string.IsNullOrWhiteSpace(assign.Permission) ? null : assign.Permission,
                ZoneLevel = assign.ZoneLevel,
                JurisdictionLevelId = levelId,
                OrgUnitIds = units,
                DesignationIds = assign.DesignationIds.Distinct().ToList()
            };
            var zone = WorkflowEngine.ZoneFromInstance(instance);
            zone.Values = values;
            return (rule, zone);
        }
    }
}
