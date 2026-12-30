using ATOGRegistration.Workflow.Models.Constants;
using ATOGRegistration.Workflow.Models.Dtos.Adapters;
using ATOGRegistration.Workflow.Models.Dtos.Graph;
using ATOGRegistration.Workflow.Models.Dtos.Runtime;
using ATOGRegistration.Workflow.Models.Entities;
using ATOGRegistration.Workflow.Models.Enums;

namespace ATOGRegistration.Workflow.Services
{
    /// <summary>Single source of truth for which actions a task offers (used by the engine and the task screen).</summary>
    public class WorkflowActionCatalog
    {
        private static readonly ActionDefinition[] ReplyActions =
        {
            new() { Key = ActionKinds.Reply, Kind = ActionKinds.Reply, Label = "Send Remarks", Remarks = true, Style = "primary" }
        };

        private static readonly ActionDefinition[] ResubmitActions =
        {
            new() { Key = ActionKinds.Resubmit, Kind = ActionKinds.Resubmit, Label = "Resubmit", Style = "primary" }
        };

        private readonly WorkflowNodeHandlerRegistry _handlers;

        /// <summary>
        /// How remarks are asked for. Returning to the applicant, putting on hold and rejecting/cancelling (a wired
        /// action into such an End) always need a reason; otherwise the action's setting (default optional).
        /// </summary>
        public static string RemarksMode(CompiledWorkflow workflow, string nodeId, ActionDefinition action)
        {
            if (action.Kind is ActionKinds.Applicant or ActionKinds.Hold || Rejects(workflow, nodeId, action))
                return FieldModes.Required;
            if (action.Kind is ActionKinds.Pull or ActionKinds.Release)
                return FieldModes.Hidden;
            if (action.RemarksMode is FieldModes.Hidden or FieldModes.Optional or FieldModes.Required)
                return action.RemarksMode;
            return action.Remarks ? FieldModes.Required : FieldModes.Optional;
        }

        /// <summary>
        /// After-end actions: reject/cancel and reopen always need a reason; a page action as configured; an edit none
        /// (its form page records it, and the history shows each answer changed); issuing optional.
        /// </summary>
        public static string RemarksMode(EndActionDefinition action) =>
            action.Behaviour is EndActionBehaviours.Edit or EndActionBehaviours.Issue ? FieldModes.Optional
            : action.Behaviour != EndActionBehaviours.OpenPage || action.Remarks ? FieldModes.Required : FieldModes.Optional;

        /// <summary>The after-end action is carried out by a host page (its own, or the form edit page) and reported back.</summary>
        public static bool OpensPage(EndActionDefinition action) =>
            action.Behaviour is EndActionBehaviours.OpenPage or EndActionBehaviours.Edit;

        /// <summary>
        /// hidden | optional | required: the report form asked with this action, its own (FormId) or the step's (hidden
        /// when neither is set).
        /// </summary>
        public static string StageFormMode(WorkflowNode node, ActionDefinition action) =>
            action.StageFormMode is FieldModes.Optional or FieldModes.Required && FormOf(node, action) != null
                ? action.StageFormMode
                : FieldModes.Hidden;

        /// <summary>
        /// The report form an action asks for: its own (opened in its dialog), else the step's form on the page (officer
        /// steps only). Null when there is none.
        /// </summary>
        public static (string FormId, string? Title, bool OwnForm)? FormOf(WorkflowNode node, ActionDefinition action)
        {
            if (!string.IsNullOrWhiteSpace(action.FormId))
                return (action.FormId, action.FormTitle, true);
            if (node.Type != NodeTypes.Review)
                return null;
            var settings = WorkflowJson.ReadParams<ReviewParams>(node.Params);
            return string.IsNullOrWhiteSpace(settings.StageFormId) ? null : (settings.StageFormId, settings.StageFormTitle, false);
        }

        public static string DocumentMode(ActionDocumentParams? document) =>
            document?.Mode is FieldModes.Optional or FieldModes.Required ? document.Mode : FieldModes.Hidden;

        /// <summary>The report offered for download above the action's upload box (null: none, or no upload asked).</summary>
        public static string? DocumentReportFormId(ActionDocumentParams? document) =>
            DocumentMode(document) != FieldModes.Hidden && !string.IsNullOrWhiteSpace(document!.ReportFormId) ? document.ReportFormId.Trim() : null;

        /// <summary>
        /// Why the action cannot be taken yet: the report it offers for download (to sign and upload back) has not been
        /// saved on this application. Null when it has, or the action offers none.
        /// </summary>
        public static string? MissingDocumentReport(ActionDocumentParams? document, WorkflowState state, string actionLabel)
        {
            var formId = DocumentReportFormId(document);
            if (formId == null || state.Reports.Keys.Any(k => string.Equals(k, formId, StringComparison.OrdinalIgnoreCase)))
                return null;
            return $"Save the report first: '{actionLabel}' offers it for download, to sign and upload back.";
        }

        /// <summary>A wired action straight into an End that rejects or cancels the application.</summary>
        public static bool Rejects(CompiledWorkflow workflow, string nodeId, ActionDefinition action)
        {
            if (action.Kind != ActionKinds.Wired)
                return false;
            var target = workflow.FindNode(workflow.FindStepAfter(workflow.FindTarget(nodeId, action.Key)));
            return target?.Type == NodeTypes.End
                && WorkflowJson.ReadParams<EndParams>(target.Params).Outcome is WfStatus.Rejected or WfStatus.Cancelled;
        }

        public WorkflowActionCatalog(WorkflowNodeHandlerRegistry handlers)
        {
            _handlers = handlers;
        }

        public IReadOnlyList<ActionDefinition> GetTaskActions(utblWfTask task, WorkflowNode node) => task.TaskType switch
        {
            WfTaskType.Official when NeedsPull(task, node) => new[] { PullAction(node) },
            WfTaskType.Official when CanRelease(task, node) => _handlers.Get(node.Type).GetActions(node).Append(ReleaseAction(node)).ToList(),
            WfTaskType.Consult => ReplyActions,
            // External events and generation complete through host signals, not buttons
            WfTaskType.External or WfTaskType.Generate => Array.Empty<ActionDefinition>(),
            // A dynamic "Return to Applicant" task lives on the officer step that returned it
            WfTaskType.Applicant when node.Type != NodeTypes.ApplicantAction => ResubmitActions,
            _ => _handlers.Get(node.Type).GetActions(node)
        };

        /// <summary>
        /// After-end actions a finished instance still offers: those of the End step it finished on, except the ones
        /// that would set the status it already has and the "issue" ones already taken.
        /// </summary>
        public static IReadOnlyList<EndActionDefinition> GetEndActions(CompiledWorkflow workflow, utblWfInstance instance, WorkflowState state)
        {
            var node = instance.CompletedOn == null ? null : workflow.FindNode(instance.CurrentNodeId);
            if (node == null || node.Type != NodeTypes.End)
                return Array.Empty<EndActionDefinition>();

            return WorkflowJson.ReadParams<EndParams>(node.Params).AfterEndActions
                .Where(a => a.Behaviour is EndActionBehaviours.OpenPage or EndActionBehaviours.Reopen or EndActionBehaviours.Edit
                    || (a.Behaviour == EndActionBehaviours.Issue ? !state.IssuedEndActions.Contains(a.Key) : a.Outcome != instance.Status))
                .ToList();
        }

        public static AssignmentRule EndActionRule(EndActionDefinition action) => new()
        {
            Roles = action.Roles,
            PermissionKey = string.IsNullOrWhiteSpace(action.Permission) ? null : action.Permission,
            ZoneLevel = WfZoneLevel.State
        };

        /// <summary>Waiting in the pool of a step whose officers must pull applications first.</summary>
        public static bool NeedsPull(utblWfTask task, WorkflowNode node) =>
            node.Type == NodeTypes.Review
            && task.Status == WfTaskStatus.Pending && task.AssignedToId == null && task.ClaimedById == null
            && WorkflowJson.ReadParams<ReviewParams>(node.Params).RequirePull;

        /// <summary>A return or hold that lets the applicant change the form: it sends back the documents marked with a problem.</summary>
        public static bool SendsBackDocuments(ActionDefinition action) =>
            action.Kind is ActionKinds.Applicant or ActionKinds.Hold && action.ApplicantMayChange != ApplicantChangeScopes.Payment;

        /// <summary>Pulled by an officer on a step that lets them put it back in the pool.</summary>
        public static bool CanRelease(utblWfTask task, WorkflowNode node)
        {
            if (node.Type != NodeTypes.Review || task.Status != WfTaskStatus.Claimed || task.ClaimedById == null)
                return false;
            var settings = WorkflowJson.ReadParams<ReviewParams>(node.Params);
            return settings.RequirePull && settings.AllowRelease;
        }

        private static ActionDefinition ReleaseAction(WorkflowNode node)
        {
            var label = WorkflowJson.ReadParams<ReviewParams>(node.Params).ReleaseLabel;
            return new ActionDefinition
            {
                Key = ActionKinds.Release,
                Kind = ActionKinds.Release,
                Label = string.IsNullOrWhiteSpace(label) ? "Release application" : label,
                Style = "secondary",
                ConfirmMessage = "The application goes back to the pool for any eligible officer to pull."
            };
        }

        private static ActionDefinition PullAction(WorkflowNode node)
        {
            var label = WorkflowJson.ReadParams<ReviewParams>(node.Params).PullLabel;
            return new ActionDefinition
            {
                Key = ActionKinds.Pull,
                Kind = ActionKinds.Pull,
                Label = string.IsNullOrWhiteSpace(label) ? "Pull application" : label,
                Style = "primary"
            };
        }

        public static List<StepOptionDto> GetChooseStepTargets(CompiledWorkflow workflow, WorkflowState state, WorkflowNode node, ActionDefinition action)
        {
            var ids = action.Allowed == "list"
                ? action.Targets
                : state.Visited.Where(id => id != node.Id).ToList();

            return ids
                .Select(workflow.FindNode)
                .Where(n => n != null)
                .Select(n => new StepOptionDto { NodeId = n!.Id, Name = n.Name })
                .ToList();
        }
    }
}
