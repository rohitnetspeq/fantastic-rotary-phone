using ATOGRegistration.Workflow.Interfaces;
using ATOGRegistration.Workflow.Models.Constants;
using ATOGRegistration.Workflow.Models.Dtos.Definitions;
using ATOGRegistration.Workflow.Models.Dtos.Graph;
using ATOGRegistration.Workflow.Models.Enums;
using System.Text.RegularExpressions;

namespace ATOGRegistration.Workflow.Services.Handlers
{
    /// <summary>Entry point: fires when the application is finally submitted.</summary>
    public class ApplicationSubmittedHandler : WorkflowNodeHandlerBase
    {
        public override string NodeType => NodeTypes.ApplicationSubmitted;

        public override NodeDescriptor Describe() => new()
        {
            Type = NodeType,
            Label = "Application Submitted",
            Category = "Trigger",
            Icon = "fa-play",
            Description = "Starts the workflow when the application is submitted.",
            IsTrigger = true,
            StaticOutputs = { OutputKeys.Next }
        };

        public override IReadOnlyList<string> GetOutputs(WorkflowNode node) => new[] { OutputKeys.Next };

        public override Task<NodeResult> EnterAsync(INodeExecutionContext context) =>
            Task.FromResult(NodeResult.Continue(OutputKeys.Next));
    }

    /// <summary>
    /// A fixed applicant stage every application passes (upload documents, acknowledge, correct), reached by a
    /// connection. Ad-hoc corrections use a review's "Return to applicant" button instead and need no step. With a
    /// deadline and "expire", an applicant who does not act in time is sent along the Expired connection.
    /// </summary>
    public class ApplicantActionHandler : WorkflowNodeHandlerBase
    {
        private static readonly string[] Kinds =
        {
            ApplicantActionKinds.Correction, ApplicantActionKinds.Upload, ApplicantActionKinds.Acknowledge, ApplicantActionKinds.Provide
        };

        public override string NodeType => NodeTypes.ApplicantAction;

        public override NodeDescriptor Describe() => new()
        {
            Type = NodeType,
            Label = "Applicant Action",
            Category = "Applicant",
            Icon = "fa-user-edit",
            Description = "A fixed applicant stage every application passes, e.g. fill in the next part of the form, upload documents or acknowledge after approval. "
                + "For corrections a reviewer asks for, use the review's Return to applicant button instead (no step needed).",
            StaticOutputs = { OutputKeys.Resubmitted }
        };

        public static bool Expires(ApplicantActionParams settings) =>
            settings.OnDeadline == DeadlineBehaviours.Expire && settings.DeadlineDays > 0;

        public override IReadOnlyList<string> GetOutputs(WorkflowNode node) =>
            Expires(ReadParams<ApplicantActionParams>(node))
                ? new[] { OutputKeys.Resubmitted, OutputKeys.Expired }
                : new[] { OutputKeys.Resubmitted };

        /// <summary>The applicant's button: its text follows what the applicant must do.</summary>
        public override IReadOnlyList<ActionDefinition> GetActions(WorkflowNode node) => new[]
        {
            new ActionDefinition
            {
                Key = OutputKeys.Resubmitted,
                Kind = ActionKinds.Wired,
                Style = "primary",
                Label = ReadParams<ApplicantActionParams>(node).Kind switch
                {
                    ApplicantActionKinds.Upload => "Submit documents",
                    ApplicantActionKinds.Acknowledge => "Acknowledge",
                    ApplicantActionKinds.Provide => "Submit",
                    _ => "Resubmit"
                }
            }
        };

        public override IEnumerable<ValidationIssue> Validate(WorkflowNode node, CompiledWorkflow workflow)
        {
            var settings = ReadParams<ApplicantActionParams>(node);
            if (settings.Status is not (WfStatus.ReturnedToApplicant or WfStatus.OnHold or WfStatus.PendingWithApplicant))
                yield return ValidationIssue.Error($"'{node.Name}': show the application as Returned for correction, On hold or Pending with applicant.", node.Id);
            if (!Kinds.Contains(settings.Kind))
                yield return ValidationIssue.Error($"'{node.Name}': choose what the applicant must do.", node.Id);
            if (settings.Kind == ApplicantActionKinds.Provide && settings.EditableFields.Count == 0)
                yield return ValidationIssue.Error($"'{node.Name}': choose the fields the applicant fills in at this step.", node.Id);
            if (settings.OnDeadline == DeadlineBehaviours.Expire && !(settings.DeadlineDays > 0))
                yield return ValidationIssue.Error($"'{node.Name}': set the deadline (days) after which it expires.", node.Id);
            if (settings.OnDeadline is not (DeadlineBehaviours.Remind or DeadlineBehaviours.Expire))
                yield return ValidationIssue.Error($"'{node.Name}': choose what happens when the deadline passes.", node.Id);
        }

        public override async Task<NodeResult> EnterAsync(INodeExecutionContext context)
        {
            var settings = context.GetParams<ApplicantActionParams>();
            await context.CreateTaskAsync(new TaskSpec
            {
                TaskType = WfTaskType.Applicant,
                SlaHours = settings.DeadlineDays * 24,
                ReturnedFieldsJson = settings.EditableFields.Count > 0 ? WorkflowJson.Serialize(settings.EditableFields) : null
            });
            return NodeResult.Wait(settings.Status is WfStatus.OnHold or WfStatus.PendingWithApplicant ? settings.Status : WfStatus.ReturnedToApplicant);
        }

        /// <summary>Default message to the applicant when the step has none.</summary>
        public static string DefaultInstructions(ApplicantActionParams settings) => settings.Kind switch
        {
            ApplicantActionKinds.Upload => "Please upload the requested documents and submit.",
            ApplicantActionKinds.Acknowledge => "Please read and acknowledge to continue.",
            ApplicantActionKinds.Provide => "Please fill in the requested details and submit.",
            _ => "Please correct your application and resubmit."
        };
    }

    /// <summary>
    /// Waits for an event the web application reports (payment, inspection report, NOC…). Anywhere in the flow; passes
    /// straight through when the event was already reported or "already done when" holds.
    /// </summary>
    public class WaitForEventHandler : WorkflowNodeHandlerBase
    {
        private static readonly Regex EventKeyPattern = new("^[A-Za-z0-9_-]{1,50}$", RegexOptions.Compiled);

        /// <summary>Statuses an application can have while it waits.</summary>
        public static readonly WfStatus[] WaitStatuses =
        {
            WfStatus.Submitted, WfStatus.UnderReview, WfStatus.InProgress, WfStatus.ApprovedPaymentPending, WfStatus.GenerationPending
        };

        public override string NodeType => NodeTypes.WaitForEvent;

        public override NodeDescriptor Describe() => new()
        {
            Type = NodeType,
            Label = "Wait for Event",
            Category = "External",
            Icon = "fa-hourglass-half",
            Description = "Waits for something your web application reports, e.g. a payment or an inspection report. Place it anywhere; it passes straight through when it already happened.",
            StaticOutputs = { OutputKeys.Done }
        };

        public override IReadOnlyList<string> GetOutputs(WorkflowNode node) => new[] { OutputKeys.Done };

        // Officers' "stay" buttons: an arrow from them is optional ("also do": notify, update fields)
        public override IReadOnlyList<string> GetOptionalOutputs(WorkflowNode node) =>
            ReadParams<WaitForEventParams>(node).OfficerActions.Select(a => a.Key).ToList();

        public static bool IsValidEventKey(string? key) => key != null && EventKeyPattern.IsMatch(key);

        public override IEnumerable<ValidationIssue> Validate(WorkflowNode node, CompiledWorkflow workflow)
        {
            var settings = ReadParams<WaitForEventParams>(node);
            if (!IsValidEventKey(settings.EventKey))
                yield return ValidationIssue.Error($"'{node.Name}': the event key must be 1-50 letters, digits, '-' or '_' (e.g. payment).", node.Id);
            if (string.IsNullOrWhiteSpace(settings.Label))
                yield return ValidationIssue.Error($"'{node.Name}': say what is awaited (e.g. Licence fee).", node.Id);
            if (!WaitStatuses.Contains(settings.WaitStatus))
                yield return ValidationIssue.Error($"'{node.Name}': choose the status shown while waiting.", node.Id);
            if (!string.IsNullOrWhiteSpace(settings.ReceiptVerifierLevel) && !settings.ReceiptVerifierRoles.Any(r => !string.IsNullOrWhiteSpace(r)))
                yield return ValidationIssue.Error($"'{node.Name}': choose the roles that verify bank receipts (the jurisdiction only narrows them).", node.Id);
            if (!string.IsNullOrWhiteSpace(settings.ReceiptVerifierStepId)
                && workflow.FindNode(settings.ReceiptVerifierStepId)?.Type is not (NodeTypes.Review or NodeTypes.GenerateDocument))
                yield return ValidationIssue.Error($"'{node.Name}': bank receipts are verified by the officer of an officer step; choose one.", node.Id);

            // Officers' "stay" buttons while waiting
            if (settings.OfficerActions.Count == 0)
                yield break;
            if (!settings.OfficerRoles.Any(r => !string.IsNullOrWhiteSpace(r)))
                yield return ValidationIssue.Error($"'{node.Name}': choose the roles of the officers who may use its buttons while it waits.", node.Id);
            var keys = new HashSet<string>(StringComparer.Ordinal);
            foreach (var action in settings.OfficerActions)
            {
                var label = string.IsNullOrWhiteSpace(action.Label) ? action.Key : action.Label;
                if (string.IsNullOrWhiteSpace(action.Key) || string.IsNullOrWhiteSpace(action.Label))
                    yield return ValidationIssue.Error($"'{node.Name}': every officer button needs a key and a label.", node.Id);
                else if (action.Key == OutputKeys.Done || !keys.Add(action.Key))
                    yield return ValidationIssue.Error($"'{node.Name}': officer button key '{action.Key}' is duplicated or reserved.", node.Id);
                if (action.Kind != ActionKinds.Stay)
                    yield return ValidationIssue.Error($"'{node.Name}': '{label}' must record without moving the application (Stay); the wait ends when the event is reported.", node.Id);
                if (!FieldModes.IsKnown(action.RemarksMode))
                    yield return ValidationIssue.Error($"'{node.Name}': '{label}' remarks must be hidden, optional or required.", node.Id);
                if (action.StageFormMode is FieldModes.Optional or FieldModes.Required && string.IsNullOrWhiteSpace(action.FormId))
                    yield return ValidationIssue.Error($"'{node.Name}': '{label}' can only ask for its own form here (a wait has no step form).", node.Id);
                foreach (var issue in ValidateDocument(action.Document, node, $"{node.Name} ? {label}"))
                    yield return issue;
                foreach (var issue in ValidateOtp(action, node))
                    yield return issue;
                foreach (var issue in ValidateAppointment(action, node))
                    yield return issue;
                foreach (var issue in ValidateSuggestions(action.Suggestions, !string.IsNullOrWhiteSpace(action.FormId), node, $"{node.Name} ? {label}"))
                    yield return issue;
                foreach (var issue in ValidateCustom(action.Custom, node, $"{node.Name} ? {label}"))
                    yield return issue;
                foreach (var issue in ValidateFieldUpdates(action.SetFields, node, $"{node.Name} ? {label}"))
                    yield return issue;
            }
        }

        /// <summary>The step lets officers verify bank receipts at Bank Receipts (roles set).</summary>
        public static bool HasReceiptVerifiers(WaitForEventParams settings) =>
            settings.ReceiptVerifierRoles.Any(r => !string.IsNullOrWhiteSpace(r)) || !string.IsNullOrWhiteSpace(settings.ReceiptVerifierStepId);

        public override async Task<NodeResult> EnterAsync(INodeExecutionContext context)
        {
            var settings = context.GetParams<WaitForEventParams>();

            // Already happened: reported earlier, or the web application's own data says so
            if (context.State.Events.ContainsKey(settings.EventKey.ToLowerInvariant()))
                return NodeResult.Continue(OutputKeys.Done);
            if (!WorkflowConditionContext.IsEmpty(settings.DoneWhen) && await context.EvaluateAsync(settings.DoneWhen!))
                return NodeResult.Continue(OutputKeys.Done);

            await context.CreateTaskAsync(new TaskSpec
            {
                TaskType = WfTaskType.External,
                SlaHours = settings.DeadlineHours,
                AssignToApplicant = settings.ApplicantActs
            });
            return NodeResult.Wait(settings.WaitStatus);
        }
    }

    /// <summary>A configured officer generates the certificate/licence with the host's existing process.</summary>
    public class GenerateDocumentHandler : WorkflowNodeHandlerBase
    {
        public override string NodeType => NodeTypes.GenerateDocument;

        public override NodeDescriptor Describe() => new()
        {
            Type = NodeType,
            Label = "Generate Certificate / Licence",
            Category = "Officer",
            Icon = "fa-certificate",
            Description = "Assigned officer generates the certificate or licence; continues when the web application reports it generated.",
            StaticOutputs = { OutputKeys.Generated }
        };

        public override IReadOnlyList<string> GetOutputs(WorkflowNode node) => new[] { OutputKeys.Generated };

        public override IEnumerable<ValidationIssue> Validate(WorkflowNode node, CompiledWorkflow workflow)
        {
            var p = ReadParams<GenerateDocumentParams>(node);
            return ValidateAssignment(p.Assign, node, workflow).Concat(ValidateCustom(p.Custom, node, node.Name));
        }

        public override async Task<NodeResult> EnterAsync(INodeExecutionContext context)
        {
            var settings = context.GetParams<GenerateDocumentParams>();
            await context.CreateTaskAsync(new TaskSpec
            {
                TaskType = WfTaskType.Generate,
                Assign = settings.Assign,
                SlaHours = settings.SlaHours
            });
            return NodeResult.Wait(WfStatus.GenerationPending);
        }
    }

    /// <summary>Routes on form data / application fields. Cases are evaluated in order; otherwise "default".</summary>
    public class ConditionHandler : WorkflowNodeHandlerBase
    {
        public override string NodeType => NodeTypes.Condition;

        public override NodeDescriptor Describe() => new()
        {
            Type = NodeType,
            Label = "Condition",
            Category = "Logic",
            Icon = "fa-code-branch",
            Description = "Chooses the path based on the application's data.",
            StaticOutputs = { OutputKeys.Default }
        };

        public override IReadOnlyList<string> GetOutputs(WorkflowNode node) =>
            ReadParams<ConditionParams>(node).Cases.Select(c => c.Key).Append(OutputKeys.Default).ToList();

        public override IEnumerable<ValidationIssue> Validate(WorkflowNode node, CompiledWorkflow workflow)
        {
            var settings = ReadParams<ConditionParams>(node);
            if (settings.Cases.Count == 0)
                yield return ValidationIssue.Error($"'{node.Name}': add at least one case.", node.Id);

            foreach (var duplicate in settings.Cases.GroupBy(c => c.Key).Where(g => g.Count() > 1 || g.Key == OutputKeys.Default))
                yield return ValidationIssue.Error($"'{node.Name}': case key '{duplicate.Key}' is duplicated or reserved.", node.Id);

            foreach (var c in settings.Cases.Where(c => !HasRule(c.When)))
                yield return ValidationIssue.Error($"'{node.Name}': case '{c.Label ?? c.Key}' has no condition.", node.Id);
        }

        public override async Task<NodeResult> EnterAsync(INodeExecutionContext context)
        {
            foreach (var c in context.GetParams<ConditionParams>().Cases)
            {
                if (await context.EvaluateAsync(c.When))
                    return NodeResult.Continue(c.Key);
            }
            return NodeResult.Continue(OutputKeys.Default);
        }

        private static bool HasRule(ConditionExpression e) =>
            !string.IsNullOrEmpty(e.Field) || (e.All?.Any(HasRule) ?? false) || (e.Any?.Any(HasRule) ?? false);
    }

    /// <summary>Sets fields of the application record (e.g. IsPaid, ValidTill), then continues.</summary>
    public class UpdateFieldsHandler : WorkflowNodeHandlerBase
    {
        public override string NodeType => NodeTypes.UpdateFields;

        public override NodeDescriptor Describe() => new()
        {
            Type = NodeType,
            Label = "Update Fields",
            Category = "Automation",
            Icon = "fa-pen-to-square",
            Description = "Sets fields of the application (e.g. IsPaid, ValidTill), then continues.",
            StaticOutputs = { OutputKeys.Next }
        };

        public override IReadOnlyList<string> GetOutputs(WorkflowNode node) => new[] { OutputKeys.Next };

        public override IEnumerable<ValidationIssue> Validate(WorkflowNode node, CompiledWorkflow workflow)
        {
            var settings = ReadParams<UpdateFieldsParams>(node);
            if (settings.SetFields.Count == 0)
                yield return ValidationIssue.Error($"'{node.Name}': add at least one field to set.", node.Id);
            foreach (var issue in ValidateFieldUpdates(settings.SetFields, node, node.Name))
                yield return issue;
        }

        public override async Task<NodeResult> EnterAsync(INodeExecutionContext context)
        {
            await context.SetFieldsAsync(context.GetParams<UpdateFieldsParams>().SetFields);
            return NodeResult.Continue(OutputKeys.Next);
        }
    }

    /// <summary>Queues a notification (delivered by the outbox worker) and continues.</summary>
    public class NotifyHandler : WorkflowNodeHandlerBase
    {
        public override string NodeType => NodeTypes.Notify;

        public override NodeDescriptor Describe() => new()
        {
            Type = NodeType,
            Label = "Notify",
            Category = "Automation",
            Icon = "fa-bell",
            Description = "Sends a notification, then continues: to the applicant, the officer who acted, the next officer, "
                + "an earlier step's officer, a role (optionally in the application's jurisdiction) or a user. "
                + "Place it on any arrow, e.g. between two officer steps.",
            StaticOutputs = { OutputKeys.Next }
        };

        public override IReadOnlyList<string> GetOutputs(WorkflowNode node) => new[] { OutputKeys.Next };

        public override IEnumerable<ValidationIssue> Validate(WorkflowNode node, CompiledWorkflow workflow)
        {
            var messages = ReadParams<NotifyParams>(node).AllMessages().ToList();
            for (var i = 0; i < messages.Count; i++)
            {
                var name = messages.Count == 1 ? node.Name : $"{node.Name} ? message {i + 1}";
                foreach (var issue in ValidateMessage(messages[i], name, node.Id, workflow, forEvents: false))
                    yield return issue;
            }
        }

        /// <summary>
        /// Checks one message of a Notify step or workflow notification. <paramref name="forEvents"/>: a workflow
        /// notification, which may also tell the officer who had the application before.
        /// </summary>
        internal static IEnumerable<ValidationIssue> ValidateMessage(NotifyMessage settings, string name, string? nodeId,
            CompiledWorkflow workflow, bool forEvents)
        {
            foreach (var unknown in settings.Channels.Where(c => !NotifyChannels.All.Contains(c)))
                yield return ValidationIssue.Error($"'{name}': unknown channel '{unknown}'.", nodeId);
            var smsOnly = settings.Channels.Count > 0 && settings.Channels.All(c => c == NotifyChannels.Sms);
            if (string.IsNullOrWhiteSpace(settings.Message) && !(smsOnly && !string.IsNullOrWhiteSpace(settings.SmsText)))
                yield return ValidationIssue.Error($"'{name}': enter the notification message.", nodeId);
            if (settings.Channels.Contains(NotifyChannels.Sms) && string.IsNullOrWhiteSpace(settings.SmsText))
                yield return ValidationIssue.Warning($"'{name}': no SMS text of its own, so the SMS is the host's text for Notify steps (none set there: no SMS).", nodeId);
            if (!string.IsNullOrWhiteSpace(settings.SmsText) && string.IsNullOrWhiteSpace(settings.SmsTemplateId))
                yield return ValidationIssue.Warning($"'{name}': enter the DLT template id of the SMS text; most gateways refuse an SMS without it.", nodeId);
            var to = settings.RecipientsOrDefault;
            if (to.Count == 0)
                yield return ValidationIssue.Error($"'{name}': choose who is told.", nodeId);
            foreach (var unknown in to.Where(r => !NotifyRecipients.All.Contains(r)))
                yield return ValidationIssue.Error($"'{name}': unknown recipient '{unknown}'.", nodeId);
            if (!forEvents && to.Contains(NotifyRecipients.PreviousOfficer))
                yield return ValidationIssue.Error($"'{name}': \"the officer who had it before\" is only for the workflow's notifications on events (reassigned, taken back…).", nodeId);
            if (to.Contains(NotifyRecipients.Role) && settings.Roles.Count == 0 && string.IsNullOrWhiteSpace(settings.Permission))
                yield return ValidationIssue.Error($"'{name}': select the roles to notify.", nodeId);
            if (to.Contains(NotifyRecipients.User) && string.IsNullOrWhiteSpace(settings.UserId))
                yield return ValidationIssue.Error($"'{name}': select the user to notify.", nodeId);
            if (to.Contains(NotifyRecipients.StepOfficer)
                && workflow.FindNode(settings.StepNodeId)?.Type is not (NodeTypes.Review or NodeTypes.GenerateDocument))
                yield return ValidationIssue.Error($"'{name}': select the officer step whose officer is told.", nodeId);
            if (!string.IsNullOrWhiteSpace(settings.ApplicantContact) && !NotifyApplicantContact.All.Contains(settings.ApplicantContact))
                yield return ValidationIssue.Error($"'{name}': unknown applicant contact '{settings.ApplicantContact}'.", nodeId);
            var fromForm = NotifyParams.FormPath(settings.ApplicantMobileField) != null || NotifyParams.FormPath(settings.ApplicantEmailField) != null;
            if (fromForm && !to.Contains(NotifyRecipients.Applicant))
                yield return ValidationIssue.Warning($"'{name}': the applicant's contact questions are only used when the applicant is told.", nodeId);
            if (settings.ApplicantContact == NotifyApplicantContact.FormOnly && !fromForm)
                yield return ValidationIssue.Error($"'{name}': choose the form questions holding the applicant's mobile or email.", nodeId);
        }

        public override async Task<NodeResult> EnterAsync(INodeExecutionContext context)
        {
            var settings = context.GetParams<NotifyParams>();
            // One notification per message: each has its own people, texts and DLT template
            foreach (var message in settings.AllMessages())
                await EnqueueAsync(context, message, message == settings ? settings.Recipients : null);
            return NodeResult.Continue(OutputKeys.Next);
        }

        private static async Task EnqueueAsync(INodeExecutionContext context, NotifyMessage settings, string? legacyRecipients)
        {
            // Values the texts read ({data.plotNo}, {reports.<form>.visitDate}…), as they are now
            var values = new Dictionary<string, string?>(StringComparer.OrdinalIgnoreCase);
            foreach (var path in NotifyFillIns.StepPaths(settings.Subject, settings.Message, settings.SmsText))
                values[path] = NotifyFillIns.Text(await context.ResolveAsync(path));

            // The applicant's contact as answered in the form (filled on their behalf by a VLE or an officer)
            var to = settings.RecipientsOrDefault;
            var toApplicant = to.Contains(NotifyRecipients.Applicant);
            async Task<string?> AnswerAsync(string? field) =>
                toApplicant && NotifyParams.FormPath(field) is { } path ? ContactText(await context.ResolveAsync(path)) : null;
            var applicantFromForm = toApplicant
                && (NotifyParams.FormPath(settings.ApplicantMobileField) != null || NotifyParams.FormPath(settings.ApplicantEmailField) != null);

            context.EnqueueOutbox(OutboxEvents.Notify, new
            {
                context.Instance.Id,
                context.Instance.SubjectId,
                context.Instance.SubjectNumber,
                context.Instance.ApplicantUserId,
                Recipients = legacyRecipients ?? NotifyRecipients.Applicant,
                To = to,
                settings.Roles,
                Permission = string.IsNullOrWhiteSpace(settings.Permission) ? null : settings.Permission.Trim(),
                JurisdictionLevel = string.IsNullOrWhiteSpace(settings.JurisdictionLevel) ? null : settings.JurisdictionLevel.Trim(),
                settings.ZoneLevel,
                settings.StepNodeId,
                settings.UserId,
                ActorId = context.Actor.UserId,
                ActorName = context.Actor.DisplayName,
                context.ActionLabel,
                context.Remarks,
                context.PreviousOfficerId,
                settings.Subject,
                settings.Message,
                settings.Channels,
                SmsText = string.IsNullOrWhiteSpace(settings.SmsText) ? null : settings.SmsText.Trim(),
                SmsTemplateId = string.IsNullOrWhiteSpace(settings.SmsTemplateId) ? null : settings.SmsTemplateId.Trim(),
                ApplicantFromForm = applicantFromForm,
                ApplicantMobile = await AnswerAsync(settings.ApplicantMobileField),
                ApplicantEmail = await AnswerAsync(settings.ApplicantEmailField),
                ApplicantName = await AnswerAsync(settings.ApplicantNameField),
                ApplicantContact = string.IsNullOrWhiteSpace(settings.ApplicantContact) ? null : settings.ApplicantContact.Trim(),
                Values = values
            });
        }

        /// <summary>An answer as typed (a mobile number may be a number in the data); never read as a date.</summary>
        private static string? ContactText(System.Text.Json.JsonElement? element) => element?.ValueKind switch
        {
            System.Text.Json.JsonValueKind.String => element.Value.GetString()?.Trim() is { Length: > 0 } text ? text : null,
            System.Text.Json.JsonValueKind.Number => element.Value.GetRawText(),
            System.Text.Json.JsonValueKind.Object => NotifyFillIns.Text(element)?.Trim(),
            _ => null
        };
    }

    /// <summary>Terminal step with an outcome.</summary>
    public class EndHandler : WorkflowNodeHandlerBase
    {
        private static readonly WfStatus[] AllowedOutcomes =
            { WfStatus.Approved, WfStatus.Completed, WfStatus.Rejected, WfStatus.Withdrawn };

        internal static readonly WfStatus[] EndActionOutcomes = { WfStatus.Rejected, WfStatus.Cancelled };

        public override string NodeType => NodeTypes.End;

        public override NodeDescriptor Describe() => new()
        {
            Type = NodeType,
            Label = "End",
            Category = "Flow",
            Icon = "fa-flag-checkered",
            Description = "Finishes the workflow with an outcome: Approved, Completed or Rejected. "
                + "Its optional \"finished\" arrow leads to Notify / Update Fields steps that run afterwards.",
            IsTerminal = true
        };

        public override IReadOnlyList<string> GetOptionalOutputs(WorkflowNode node) => new[] { OutputKeys.Finished };

        public override IEnumerable<ValidationIssue> Validate(WorkflowNode node, CompiledWorkflow workflow)
        {
            var p = ReadParams<EndParams>(node);
            if (!AllowedOutcomes.Contains(p.Outcome))
                yield return ValidationIssue.Error($"'{node.Name}': outcome must be Approved, Completed, Rejected or Withdrawn.", node.Id);
            foreach (var issue in ValidateFieldUpdates(p.SetFields, node, node.Name))
                yield return issue;

            var keys = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var action in p.AfterEndActions)
            {
                var label = string.IsNullOrWhiteSpace(action.Label) ? action.Key : action.Label;
                if (string.IsNullOrWhiteSpace(action.Key) || !keys.Add(action.Key))
                    yield return ValidationIssue.Error($"'{node.Name}': after-end action '{label}' needs a unique key.", node.Id);
                if (string.IsNullOrWhiteSpace(action.Label))
                    yield return ValidationIssue.Error($"'{node.Name}': every after-end action needs a button label.", node.Id);
                if (action.Behaviour == EndActionBehaviours.OpenPage)
                {
                    if (string.IsNullOrWhiteSpace(action.PageUrl))
                        yield return ValidationIssue.Error($"'{node.Name}': after-end action '{label}' needs the address of the page it opens.", node.Id);
                }
                else if (action.Behaviour == EndActionBehaviours.Edit)
                {
                    if (!action.EditableFields.Any(f => !string.IsNullOrWhiteSpace(f)))
                        yield return ValidationIssue.Error($"'{node.Name}': after-end action '{label}' needs the questions that may be changed.", node.Id);
                    if (action.Custom?.IsEmpty == false)
                        yield return ValidationIssue.Error($"'{node.Name}': after-end action '{label}' edits the form; custom form/submit addresses do not apply.", node.Id);
                }
                else if (action.Behaviour == EndActionBehaviours.Reopen)
                {
                    var target = string.IsNullOrEmpty(action.TargetNodeId) ? null : workflow.FindNode(action.TargetNodeId);
                    if (!string.IsNullOrEmpty(action.TargetNodeId) && target?.Type is not (NodeTypes.Review or NodeTypes.GenerateDocument))
                        yield return ValidationIssue.Error($"'{node.Name}': after-end action '{label}' must reopen at an officer step.", node.Id);
                }
                else if (action.Behaviour == EndActionBehaviours.Issue)
                {
                    // Nothing to check: it reports its key, which the licence / document rules name
                }
                else if (action.Behaviour != EndActionBehaviours.Status)
                    yield return ValidationIssue.Error($"'{node.Name}': after-end action '{label}' has unknown behaviour '{action.Behaviour}'.", node.Id);
                else if (!EndActionOutcomes.Contains(action.Outcome))
                    yield return ValidationIssue.Error($"'{node.Name}': after-end action '{label}' must reject or cancel the application.", node.Id);
                if (action.Roles.Count == 0 && string.IsNullOrWhiteSpace(action.Permission))
                    yield return ValidationIssue.Error($"'{node.Name}': choose who may use the after-end action '{label}' (roles or a permission).", node.Id);
                foreach (var issue in ValidateDocument(action.Document, node, $"{node.Name} ? {label}"))
                    yield return issue;
                if (action.Behaviour == EndActionBehaviours.OpenPage && action.Custom?.IsEmpty == false)
                    yield return ValidationIssue.Error($"'{node.Name}': after-end action '{label}' opens a page; custom form/submit addresses do not apply.", node.Id);
                foreach (var issue in ValidateCustom(action.Custom, node, $"{node.Name} ? {label}"))
                    yield return issue;
                foreach (var issue in ValidateFieldUpdates(action.SetFields, node, $"{node.Name} ? {label}"))
                    yield return issue;
            }
        }

        public override Task<NodeResult> EnterAsync(INodeExecutionContext context) =>
            Task.FromResult(NodeResult.End(context.GetParams<EndParams>().Outcome));
    }
}
