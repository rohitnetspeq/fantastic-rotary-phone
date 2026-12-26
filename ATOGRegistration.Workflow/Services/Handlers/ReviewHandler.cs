using ATOGRegistration.Workflow.Interfaces;
using ATOGRegistration.Workflow.Models.Constants;
using ATOGRegistration.Workflow.Models.Dtos.Definitions;
using ATOGRegistration.Workflow.Models.Dtos.Graph;
using ATOGRegistration.Workflow.Models.Enums;

namespace ATOGRegistration.Workflow.Services.Handlers
{
    /// <summary>Officer verification/approval step with configurable actions (forward, return, reject, mark-to...).</summary>
    public class ReviewHandler : WorkflowNodeHandlerBase
    {
        public override string NodeType => NodeTypes.Review;

        public override NodeDescriptor Describe() => new()
        {
            Type = NodeType,
            Label = "Review / Verify",
            Category = "Officer",
            Icon = "fa-user-check",
            Description = "An officer verifies the application and chooses an action: forward, approve, return or reject."
        };

        public override IReadOnlyList<ActionDefinition> GetActions(WorkflowNode node) => ReadParams<ReviewParams>(node).Actions;

        public override IReadOnlyList<string> GetOutputs(WorkflowNode node) =>
            GetActions(node).Where(a => a.Kind == ActionKinds.Wired).Select(a => a.Key).ToList();

        public override IReadOnlyList<string> GetOptionalOutputs(WorkflowNode node) =>
            GetActions(node).Where(a => ActionKinds.HasSideOutput(a.Kind)).Select(a => a.Key).ToList();

        public override IEnumerable<ValidationIssue> Validate(WorkflowNode node, CompiledWorkflow workflow)
        {
            var settings = ReadParams<ReviewParams>(node);

            foreach (var issue in ValidateAssignment(settings.Assign, node, workflow))
                yield return issue;

            if (settings.Actions.Count == 0)
            {
                yield return ValidationIssue.Error($"'{node.Name}': add at least one action.", node.Id);
                yield break;
            }

            foreach (var duplicate in settings.Actions.GroupBy(a => a.Key).Where(g => g.Count() > 1))
                yield return ValidationIssue.Error($"'{node.Name}': action key '{duplicate.Key}' is used more than once.", node.Id);

            foreach (var action in settings.Actions)
            {
                if (string.IsNullOrWhiteSpace(action.Key) || string.IsNullOrWhiteSpace(action.Label))
                    yield return ValidationIssue.Error($"'{node.Name}': every action needs a key and a label.", node.Id);

                if (action.Kind is not (ActionKinds.Wired or ActionKinds.Sender or ActionKinds.Applicant
                    or ActionKinds.ChooseStep or ActionKinds.Consult or ActionKinds.Transfer or ActionKinds.Jurisdiction or ActionKinds.OpenPage or ActionKinds.Hold
                    or ActionKinds.Stay))
                {
                    yield return ValidationIssue.Error($"'{node.Name}': action '{action.Label}' has unknown kind '{action.Kind}'.", node.Id);
                }

                if (action.Kind == ActionKinds.ChooseStep && action.Allowed == "list")
                {
                    if (action.Targets.Count == 0)
                        yield return ValidationIssue.Error($"'{node.Name}': '{action.Label}' needs at least one target step.", node.Id);

                    foreach (var target in action.Targets.Where(t => workflow.FindNode(t) == null))
                        yield return ValidationIssue.Error($"'{node.Name}': '{action.Label}' targets missing step '{target}'.", node.Id);
                }

                if (action.Kind == ActionKinds.Consult && action.AllowedRoles.Count == 0)
                    yield return ValidationIssue.Error($"'{node.Name}': '{action.Label}' needs the roles that can be marked to.", node.Id);

                if (action.Kind == ActionKinds.Transfer && action.TransferTo != null)
                {
                    var to = action.TransferTo;
                    if (!TransferTargets.IsKnown(to.By))
                        yield return ValidationIssue.Error($"'{node.Name}': '{action.Label}' transfers to unknown target '{to.By}'.", node.Id);
                    else if (to.By == TransferTargets.Role && to.Roles.Count == 0)
                        yield return ValidationIssue.Error($"'{node.Name}': '{action.Label}' needs the roles it can transfer to.", node.Id);
                    else if (to.By == TransferTargets.Permission && string.IsNullOrWhiteSpace(to.Permission))
                        yield return ValidationIssue.Error($"'{node.Name}': '{action.Label}' needs the permission officers it transfers to must hold.", node.Id);
                    else if (to.By == TransferTargets.User && string.IsNullOrWhiteSpace(to.UserId))
                        yield return ValidationIssue.Error($"'{node.Name}': '{action.Label}' needs the user it transfers to.", node.Id);
                }

                if (action.Kind == ActionKinds.Jurisdiction && action.TransferApproval is { } approval)
                {
                    if (!TransferApprovalModes.IsKnown(approval.Mode))
                        yield return ValidationIssue.Error($"'{node.Name}': '{action.Label}' has an unknown approval '{approval.Mode}'.", node.Id);
                    else if (approval.Mode == TransferApprovalModes.Role && approval.Roles.Count == 0)
                        yield return ValidationIssue.Error($"'{node.Name}': '{action.Label}' needs the roles that approve the transfer.", node.Id);
                    else if (approval.Mode == TransferApprovalModes.User && string.IsNullOrWhiteSpace(approval.UserId))
                        yield return ValidationIssue.Error($"'{node.Name}': '{action.Label}' needs the user who approves the transfer.", node.Id);
                }

                if (action.Kind is ActionKinds.Applicant or ActionKinds.Hold && action.ResubmitTo != null)
                {
                    var resubmitTo = workflow.FindNode(action.ResubmitTo);
                    if (resubmitTo == null)
                        yield return ValidationIssue.Error($"'{node.Name}': '{action.Label}' resubmits to missing step '{action.ResubmitTo}'.", node.Id);
                    else if (resubmitTo.Type is not (NodeTypes.Review or NodeTypes.Condition))
                        yield return ValidationIssue.Error($"'{node.Name}': '{action.Label}' must resubmit to an officer step or a Condition.", node.Id);
                }

                if (action.Kind is ActionKinds.Applicant or ActionKinds.Hold && !ResubmitModes.IsKnown(action.ResubmitMode))
                    yield return ValidationIssue.Error($"'{node.Name}': '{action.Label}' has unknown resubmission '{action.ResubmitMode}'.", node.Id);
                else if (action.ResubmitMode == ResubmitModes.Start && action.ResubmitTo != null)
                    yield return ValidationIssue.Warning($"'{node.Name}': '{action.Label}' starts the workflow again on resubmission; its 'resubmit to' step is not used.", node.Id);

                if (!FieldModes.IsKnown(action.StageFormMode))
                    yield return ValidationIssue.Error($"'{node.Name}': '{action.Label}' step form must be hidden, optional or required.", node.Id);
                else if (action.StageFormMode is FieldModes.Optional or FieldModes.Required && action.FormId == null
                    && string.IsNullOrWhiteSpace(settings.StageFormId))
                    yield return ValidationIssue.Error($"'{node.Name}': '{action.Label}' asks for the step form, but the step has no form selected.", node.Id);
                if (action.FormId != null && string.IsNullOrWhiteSpace(action.FormId))
                    yield return ValidationIssue.Error($"'{node.Name}': '{action.Label}' has its own form, but no report form is chosen.", node.Id);
                if (!string.IsNullOrWhiteSpace(action.FormId) && action.Kind == ActionKinds.OpenPage)
                    yield return ValidationIssue.Error($"'{node.Name}': '{action.Label}' opens a page; it cannot have its own form.", node.Id);
                foreach (var issue in ValidateThenAction(action, settings.Actions, node))
                    yield return issue;
                foreach (var issue in ValidatePrefillMappings(action.PrefillMappings, action.PrefillFromApplication && !string.IsNullOrWhiteSpace(action.FormId),
                    node, $"{node.Name} → {action.Label}"))
                    yield return issue;

                if (action.Kind == ActionKinds.OpenPage && string.IsNullOrWhiteSpace(action.PageUrl))
                    yield return ValidationIssue.Error($"'{node.Name}': '{action.Label}' needs the address of the page it opens.", node.Id);

                if (!FieldModes.IsKnown(action.RemarksMode))
                    yield return ValidationIssue.Error($"'{node.Name}': '{action.Label}' remarks must be hidden, optional or required.", node.Id);
                foreach (var issue in ValidateDocument(action.Document, node, $"{node.Name} → {action.Label}"))
                    yield return issue;

                if (action.Kind == ActionKinds.OpenPage && action.Custom?.IsEmpty == false)
                    yield return ValidationIssue.Error($"'{node.Name}': '{action.Label}' opens a page; custom form/submit addresses do not apply.", node.Id);
                foreach (var issue in ValidateCustom(action.Custom, node, $"{node.Name} → {action.Label}"))
                    yield return issue;

                foreach (var issue in ValidateFieldUpdates(action.SetFields, node, $"{node.Name} → {action.Label}"))
                    yield return issue;

                if (action.FinalApproval && action.Kind != ActionKinds.Wired)
                    yield return ValidationIssue.Error($"'{node.Name}': only wired actions can be marked as final approval.", node.Id);

                foreach (var issue in ValidatePickNextOfficer(action, node, workflow))
                    yield return issue;
                foreach (var issue in ValidateAppointment(action, node))
                    yield return issue;
                foreach (var issue in ValidateExternalCheck(action, node))
                    yield return issue;
                foreach (var issue in ValidateSuggestions(action.Suggestions, !string.IsNullOrWhiteSpace(action.FormId), node, $"{node.Name} → {action.Label}"))
                    yield return issue;
                foreach (var issue in ValidatePaymentSettings(action, node, settings.VerifiesOfflinePayments))
                    yield return issue;
                foreach (var issue in ValidateOtp(action, node))
                    yield return issue;
                foreach (var issue in ValidateChecks(action, node, settings.DocumentChecks))
                    yield return issue;
            }

            foreach (var issue in ValidateDocumentChecks(settings.DocumentChecks, node))
                yield return issue;

            if (settings.AllowRelease && !settings.RequirePull)
                yield return ValidationIssue.Warning($"'{node.Name}': releasing applications only applies when officers must pull them.", node.Id);

            if (settings.Reassign is { } reassign)
            {
                if (reassign.By is not (TransferTargets.Role or TransferTargets.Permission or TransferTargets.User))
                    yield return ValidationIssue.Error($"'{node.Name}': choose who may reassign applications (role, permission or user).", node.Id);
                else if (reassign.By == TransferTargets.Role && reassign.Roles.Count == 0)
                    yield return ValidationIssue.Error($"'{node.Name}': choose the roles that may reassign applications.", node.Id);
                else if (reassign.By == TransferTargets.Permission && string.IsNullOrWhiteSpace(reassign.Permission))
                    yield return ValidationIssue.Error($"'{node.Name}': choose the permission users need to reassign applications.", node.Id);
                else if (reassign.By == TransferTargets.User && string.IsNullOrWhiteSpace(reassign.UserId))
                    yield return ValidationIssue.Error($"'{node.Name}': choose the user who may reassign applications.", node.Id);
            }

            foreach (var issue in ValidatePrefillMappings(settings.StageFormMappings, settings.StageFormFromApplication && !string.IsNullOrWhiteSpace(settings.StageFormId),
                node, node.Name))
                yield return issue;
            foreach (var issue in ValidateSuggestions(settings.StageFormSuggestions, !string.IsNullOrWhiteSpace(settings.StageFormId), node, node.Name))
                yield return issue;

            if (settings.TakeBack is { } takeBack)
            {
                if (takeBack.By is not (TransferTargets.Role or TransferTargets.Permission or TransferTargets.User))
                    yield return ValidationIssue.Error($"'{node.Name}': choose who may take applications back (role, permission or user).", node.Id);
                else if (takeBack.By == TransferTargets.Role && takeBack.Roles.Count == 0)
                    yield return ValidationIssue.Error($"'{node.Name}': choose the roles that may take applications back.", node.Id);
                else if (takeBack.By == TransferTargets.Permission && string.IsNullOrWhiteSpace(takeBack.Permission))
                    yield return ValidationIssue.Error($"'{node.Name}': choose the permission users need to take applications back.", node.Id);
                else if (takeBack.By == TransferTargets.User && string.IsNullOrWhiteSpace(takeBack.UserId))
                    yield return ValidationIssue.Error($"'{node.Name}': choose the user who may take applications back.", node.Id);
                if (!string.IsNullOrWhiteSpace(takeBack.TargetNodeId))
                {
                    var target = workflow.FindNode(takeBack.TargetNodeId);
                    if (target?.Type != NodeTypes.Review)
                        yield return ValidationIssue.Error($"'{node.Name}': applications taken back must go to an officer step.", node.Id);
                    else if (target.Id == node.Id)
                        yield return ValidationIssue.Error($"'{node.Name}': applications taken back must go to another step than this one.", node.Id);
                }
            }

            if (!settings.Actions.Any(a => a.Kind is ActionKinds.Wired or ActionKinds.ChooseStep))
                yield return ValidationIssue.Error($"'{node.Name}': needs at least one action that moves the application on (a wired action or 'Send to step').", node.Id);
        }

        public override async Task<NodeResult> EnterAsync(INodeExecutionContext context)
        {
            var settings = context.GetParams<ReviewParams>();
            await context.CreateTaskAsync(new TaskSpec
            {
                TaskType = WfTaskType.Official,
                Assign = settings.Assign,
                SlaHours = settings.SlaHours
            });
            return NodeResult.Wait(WfStatus.UnderReview);
        }

        /// <summary>A two-step button: a "stay" button with its own form, going on to another plain button of the step.</summary>
        private static IEnumerable<ValidationIssue> ValidateThenAction(ActionDefinition action, List<ActionDefinition> actions, WorkflowNode node)
        {
            if (action.ThenAction == null)
                yield break;
            var next = actions.FirstOrDefault(a => a.Key == action.ThenAction);
            if (string.IsNullOrWhiteSpace(action.ThenAction) || next == null || next == action)
                yield return ValidationIssue.Error($"'{node.Name}': '{action.Label}' goes on to a button that is not on this step; pick another.", node.Id);
            else if (action.Kind != ActionKinds.Stay || string.IsNullOrWhiteSpace(action.FormId))
                yield return ValidationIssue.Error($"'{node.Name}': only a \"stay\" button with its own form can go on to a second step ('{action.Label}').", node.Id);
            else if (next.ThenAction != null || actions.Count(a => a.ThenAction == next.Key) > 1)
                yield return ValidationIssue.Error($"'{node.Name}': '{next.Label}' can be the second step of one button only, and cannot go on to another itself.", node.Id);
            else if (next.Kind is ActionKinds.OpenPage or ActionKinds.Pull or ActionKinds.Release)
                yield return ValidationIssue.Error($"'{node.Name}': '{next.Label}' cannot be the second step of '{action.Label}'.", node.Id);
        }
    }
}
