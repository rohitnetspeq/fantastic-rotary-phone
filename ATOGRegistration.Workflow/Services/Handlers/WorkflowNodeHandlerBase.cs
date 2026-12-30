using ATOGRegistration.Workflow.Interfaces;
using ATOGRegistration.Workflow.Models.Constants;
using ATOGRegistration.Workflow.Models.Dtos.Definitions;
using ATOGRegistration.Workflow.Models.Dtos.Graph;
using System.Text.Json;

namespace ATOGRegistration.Workflow.Services.Handlers
{
    public abstract class WorkflowNodeHandlerBase : IWorkflowNodeHandler
    {
        public abstract string NodeType { get; }

        public abstract NodeDescriptor Describe();

        public virtual IReadOnlyList<string> GetOutputs(WorkflowNode node) => Array.Empty<string>();

        public virtual IReadOnlyList<string> GetOptionalOutputs(WorkflowNode node) => Array.Empty<string>();

        public virtual IReadOnlyList<ActionDefinition> GetActions(WorkflowNode node) => Array.Empty<ActionDefinition>();

        public virtual IEnumerable<ValidationIssue> Validate(WorkflowNode node, CompiledWorkflow workflow) =>
            Array.Empty<ValidationIssue>();

        public abstract Task<NodeResult> EnterAsync(INodeExecutionContext context);

        protected static T ReadParams<T>(WorkflowNode node) where T : new() => WorkflowJson.ReadParams<T>(node.Params);

        /// <summary>Checks that an official step's assignment rule is complete.</summary>
        protected static IEnumerable<ValidationIssue> ValidateAssignment(AssignmentParams assign, WorkflowNode node, CompiledWorkflow workflow)
        {
            switch (assign.By)
            {
                case AssignBy.Role when assign.Roles.Count == 0:
                    yield return ValidationIssue.Error($"'{node.Name}': select at least one role to assign to.", node.Id);
                    break;
                case AssignBy.Permission when string.IsNullOrWhiteSpace(assign.Permission):
                    yield return ValidationIssue.Error($"'{node.Name}': select the permission that assignees must hold.", node.Id);
                    break;
                case AssignBy.User when string.IsNullOrWhiteSpace(assign.UserId):
                    yield return ValidationIssue.Error($"'{node.Name}': select the user to assign to.", node.Id);
                    break;
                case AssignBy.PreviousActor:
                    var source = workflow.FindNode(assign.NodeId);
                    if (source == null || source.Type is not (NodeTypes.Review or NodeTypes.GenerateDocument))
                        yield return ValidationIssue.Error($"'{node.Name}': 'previous officer' must point to an officer step.", node.Id);
                    break;
                case AssignBy.Applicant:
                    yield return ValidationIssue.Error($"'{node.Name}': officer steps cannot be assigned to the applicant; use an Applicant Action step.", node.Id);
                    break;
                case AssignBy.Role or AssignBy.Permission or AssignBy.User:
                    break;
                default:
                    yield return ValidationIssue.Error($"'{node.Name}': unknown assignment type '{assign.By}'.", node.Id);
                    break;
            }

            if (!OrgUnitSources.IsKnown(assign.OrgUnitFrom))
                yield return ValidationIssue.Error($"'{node.Name}': unknown department / section source '{assign.OrgUnitFrom}'.", node.Id);
            else if (assign.OrgUnitFrom == OrgUnitSources.Fixed && assign.OrgUnitIds.Count == 0)
                yield return ValidationIssue.Error($"'{node.Name}': select the departments / sections the officer must be posted in.", node.Id);
            if (assign.By is AssignBy.User or AssignBy.PreviousActor
                && (assign.OrgUnitFrom is not (null or OrgUnitSources.Any) || assign.DesignationIds.Count > 0))
                yield return ValidationIssue.Warning($"'{node.Name}': department / designation only apply when assigning by role or permission.", node.Id);

            if (assign.Strategy is not (AssignStrategies.Pool or AssignStrategies.Direct))
                yield return ValidationIssue.Error($"'{node.Name}': assignment strategy must be pool or direct.", node.Id);
        }

        /// <summary>
        /// Developer hooks must stay inside this application: Web pages start with a single "/", API endpoints with
        /// "api/" (both relative, no "..", no scheme), so a workflow cannot send a user's form or token elsewhere.
        /// </summary>
        protected static IEnumerable<ValidationIssue> ValidateCustom(CustomHandling? custom, WorkflowNode node, string where)
        {
            if (custom == null)
                yield break;
            if (!IsLocalPath(custom.FormUrl, "/"))
                yield return ValidationIssue.Error($"'{where}': the dialog form address must be a page of this site starting with / (e.g. /Inspection/ApproveForm).", node.Id);
            if (!IsLocalPath(custom.SubmitUrl, "/"))
                yield return ValidationIssue.Error($"'{where}': the submit address must be a page of this site starting with / (e.g. /Inspection/Approve).", node.Id);
            if (!IsLocalPath(custom.ApiUrl, "api/"))
                yield return ValidationIssue.Error($"'{where}': the API endpoint must start with api/ (e.g. api/inspection/approve).", node.Id);
        }

        /// <summary>Suggested answers of an officer form: a question and a formula each, once per question.</summary>
        protected static IEnumerable<ValidationIssue> ValidateSuggestions(IReadOnlyList<FieldSuggestion> suggestions, bool hasForm, WorkflowNode node, string where)
        {
            if (suggestions.Count == 0)
                yield break;
            if (!hasForm)
                yield return ValidationIssue.Error($"'{where}': suggested answers need a report form.", node.Id);
            var fields = new HashSet<string>(StringComparer.Ordinal);
            foreach (var suggestion in suggestions)
            {
                if (string.IsNullOrWhiteSpace(suggestion.Field) || string.IsNullOrWhiteSpace(suggestion.Formula))
                    yield return ValidationIssue.Error($"'{where}': every suggested answer needs a question and a formula.", node.Id);
                else if (!fields.Add(suggestion.Field.Trim()))
                    yield return ValidationIssue.Error($"'{where}': '{suggestion.Field}' has more than one suggested answer.", node.Id);
                else if (suggestion.Formula.Length > 2000)
                    yield return ValidationIssue.Error($"'{where}': the formula for '{suggestion.Field}' is too long (2000 characters at most).", node.Id);
            }
        }

        /// <summary>A button that checks with an outside system: its code as the site sets it up.</summary>
        protected static IEnumerable<ValidationIssue> ValidateExternalCheck(ActionDefinition action, WorkflowNode node)
        {
            if (action.ExternalCheck != null && (string.IsNullOrWhiteSpace(action.ExternalCheck.Code)
                || !System.Text.RegularExpressions.Regex.IsMatch(action.ExternalCheck.Code.Trim(), "^[A-Za-z0-9_-]{1,50}$")))
                yield return ValidationIssue.Error($"'{node.Name} → {action.Label}': choose the outside system to check with.", node.Id);
        }

        /// <summary>A button that books an officer's time.</summary>
        protected static IEnumerable<ValidationIssue> ValidateAppointment(ActionDefinition action, WorkflowNode node)
        {
            if (action.Appointment is not { } settings)
                yield break;
            var where = $"{node.Name} → {action.Label}";
            if (settings.Mode is not (AppointmentModes.Date or AppointmentModes.DateTime))
                yield return ValidationIssue.Error($"'{where}': the booking must be for a day or for a time.", node.Id);
            if (settings.Mode == AppointmentModes.Date && settings.PerDay is < 1 or > WorkflowAppointments.MaxPerDay)
                yield return ValidationIssue.Error($"'{where}': bookings a day must be 1 to {WorkflowAppointments.MaxPerDay}.", node.Id);
            if (settings.Mode == AppointmentModes.DateTime && settings.DurationMinutes is < 5 or > WorkflowAppointments.MaxDurationMinutes)
                yield return ValidationIssue.Error($"'{where}': a booking lasts 5 minutes to 24 hours.", node.Id);
            if (settings.Officer is not (AppointmentOfficers.Actor or AppointmentOfficers.NextOfficer))
                yield return ValidationIssue.Error($"'{where}': choose whose time is booked.", node.Id);
            else if (settings.Officer == AppointmentOfficers.NextOfficer && action.PickNextOfficer is null or FieldModes.Hidden)
                yield return ValidationIssue.Error($"'{where}': books the next officer's time, so the officer must pick the next officer.", node.Id);
            else if (settings.Officer == AppointmentOfficers.NextOfficer && settings.Required && action.PickNextOfficer != FieldModes.Required)
                yield return ValidationIssue.Warning($"'{where}': the booking is required, so picking the next officer should be required too.", node.Id);
            if (settings.MinDaysAhead < 0 || settings.MaxDaysAhead < settings.MinDaysAhead)
                yield return ValidationIssue.Error($"'{where}': the latest day to book must come after the earliest.", node.Id);
        }

        /// <summary>"Officer picks who acts next": a wired / send-to-step button leading to officer steps assigned by role or permission.</summary>
        protected static IEnumerable<ValidationIssue> ValidatePickNextOfficer(ActionDefinition action, WorkflowNode node, CompiledWorkflow workflow)
        {
            if (!FieldModes.IsKnown(action.PickNextOfficer))
            {
                yield return ValidationIssue.Error($"'{node.Name}': '{action.Label}' picking the next officer must be off, optional or required.", node.Id);
                yield break;
            }
            if (action.PickNextOfficer is null or FieldModes.Hidden)
                yield break;
            if (action.Kind is not (ActionKinds.Wired or ActionKinds.ChooseStep))
            {
                yield return ValidationIssue.Error($"'{node.Name}': '{action.Label}' can only let the officer pick the next officer when it leads to a step (wired or send to step).", node.Id);
                yield break;
            }
            if (action.Kind == ActionKinds.Wired && WorkflowNextOfficer.TargetStep(workflow, node, action, null) == null && workflow.FindTarget(node.Id, action.Key) != null)
                yield return ValidationIssue.Error($"'{node.Name}': '{action.Label}' lets the officer pick the next officer, but its arrow does not lead to an officer step assigned by role or permission.", node.Id);
        }

        /// <summary>Document checks of a step, and buttons that need them; a minimum length of remarks.</summary>
        protected static IEnumerable<ValidationIssue> ValidateChecks(ActionDefinition action, WorkflowNode node, DocumentCheckParams? checks)
        {
            if (action.RemarksMinLength is < 0 or > 500)
                yield return ValidationIssue.Error($"'{node.Name}': '{action.Label}' minimum remarks length must be 0 to 500 characters.", node.Id);
            if ((action.RequireDocumentsVerified || action.ReturnCheckedDocuments) && checks == null)
                yield return ValidationIssue.Error($"'{node.Name}': '{action.Label}' needs the step to check documents (Document checks).", node.Id);
            if (action.ReturnCheckedDocuments && action.Kind is not (ActionKinds.Applicant or ActionKinds.Hold))
                yield return ValidationIssue.Error($"'{node.Name}': '{action.Label}': only a return to the applicant or a hold can send back the documents marked.", node.Id);
            if (action.ReturnCheckedDocuments && action.ApplicantMayChange == ApplicantChangeScopes.Payment)
                yield return ValidationIssue.Error($"'{node.Name}': '{action.Label}' is for the payment only; it cannot send back documents.", node.Id);
        }

        protected static IEnumerable<ValidationIssue> ValidateDocumentChecks(DocumentCheckParams? checks, WorkflowNode node)
        {
            if (checks == null || checks.Statuses.Count == 0)
                yield break;
            if (checks.Statuses.Any(s => string.IsNullOrWhiteSpace(s.Key) || string.IsNullOrWhiteSpace(s.Label)))
                yield return ValidationIssue.Error($"'{node.Name}': every document status needs a key and a label.", node.Id);
            if (checks.Statuses.GroupBy(s => s.Key).Any(g => g.Count() > 1))
                yield return ValidationIssue.Error($"'{node.Name}': document status keys must be unique.", node.Id);
            if (!checks.Statuses.Any(s => s.Ok))
                yield return ValidationIssue.Error($"'{node.Name}': at least one document status must mean the document is fine (OK).", node.Id);
        }

        /// <summary>A one-time code before the action: sensible lengths, times and tries.</summary>
        protected static IEnumerable<ValidationIssue> ValidateOtp(ActionDefinition action, WorkflowNode node)
        {
            if (action.Otp is not { } otp)
                yield break;
            var where = $"'{node.Name}': '{action.Label}' one-time code";
            if (action.Kind == ActionKinds.OpenPage)
                yield return ValidationIssue.Error($"{where}: a button that opens a page cannot ask for a code.", node.Id);
            if (otp.Length is < 4 or > 10)
                yield return ValidationIssue.Error($"{where} must have 4 to 10 characters.", node.Id);
            if (!OtpCharacterSets.IsKnown(otp.Characters))
                yield return ValidationIssue.Error($"{where} must be digits, letters or letters and digits.", node.Id);
            if (otp.ValidMinutes is < 1 or > 60)
                yield return ValidationIssue.Error($"{where} must be valid for 1 to 60 minutes.", node.Id);
            if (otp.MaxAttempts is < 1 or > 10)
                yield return ValidationIssue.Error($"{where} must allow 1 to 10 tries.", node.Id);
            if (otp.ResendSeconds is < 0 or > 600)
                yield return ValidationIssue.Error($"{where}: a new code may be sent after 0 to 600 seconds.", node.Id);
            if (otp.Message is { Length: > 0 } message && !message.Contains("{code}", StringComparison.OrdinalIgnoreCase))
                yield return ValidationIssue.Warning($"{where}: the message has no {{code}}; only providers that make their own codes can send it.", node.Id);
            if (otp.Message?.Length > 500 || otp.Channel?.Length > 50 || otp.TemplateId?.Length > 100)
                yield return ValidationIssue.Error($"{where}: the message (500), channel (50) or template id (100) is too long.", node.Id);
        }

        /// <summary>What a button does to the applicant's fee: a return for the payment only, bank receipts, settled fees.</summary>
        protected static IEnumerable<ValidationIssue> ValidatePaymentSettings(ActionDefinition action, WorkflowNode node, bool verifiesOfflinePayments)
        {
            if (!ApplicantChangeScopes.IsKnown(action.ApplicantMayChange))
                yield return ValidationIssue.Error($"'{node.Name}': '{action.Label}' must let the applicant change the form or the payment only.", node.Id);
            else if (action.ApplicantMayChange == ApplicantChangeScopes.Payment)
            {
                if (action.Kind is not (ActionKinds.Applicant or ActionKinds.Hold))
                    yield return ValidationIssue.Error($"'{node.Name}': '{action.Label}': only a return to the applicant or a hold can be for the payment only.", node.Id);
                if (action.PickFields)
                    yield return ValidationIssue.Error($"'{node.Name}': '{action.Label}' is for the payment only; the officer cannot also tick fields to correct.", node.Id);
            }

            if (!ReceiptOutcomes.IsKnown(action.ReceiptOutcome))
                yield return ValidationIssue.Error($"'{node.Name}': '{action.Label}' must accept, reject or leave the bank receipts waiting.", node.Id);
            else if (action.ReceiptOutcome != null && !verifiesOfflinePayments)
                yield return ValidationIssue.Warning($"'{node.Name}': '{action.Label}' says what to do with bank receipts, but the step does not verify offline payments; it has no effect.", node.Id);
            else if (action.ReceiptOutcome == ReceiptOutcomes.Accept && action.Kind is ActionKinds.Applicant or ActionKinds.Hold)
                yield return ValidationIssue.Warning($"'{node.Name}': '{action.Label}' returns the application but accepts its bank receipt.", node.Id);
        }

        /// <summary>"Start from the application's answers" mappings: each names both questions (and its columns both columns).</summary>
        protected static IEnumerable<ValidationIssue> ValidatePrefillMappings(List<PrefillMapping>? mappings, bool prefills, WorkflowNode node, string where)
        {
            if (mappings == null || mappings.Count == 0)
                yield break;
            if (!prefills)
                yield return ValidationIssue.Warning($"'{where}': its form does not start from the application's answers, so the answers mapped are not copied.", node.Id);
            foreach (var mapping in mappings)
            {
                if (string.IsNullOrWhiteSpace(mapping.Field) || string.IsNullOrWhiteSpace(mapping.Source))
                    yield return ValidationIssue.Error($"'{where}': every answer copied from the application needs both the report question and the application's question.", node.Id);
                else if (mapping.Columns.Any(c => string.IsNullOrWhiteSpace(c.Field) || string.IsNullOrWhiteSpace(c.Source)))
                    yield return ValidationIssue.Error($"'{where}': every column of '{mapping.Field}' copied from the application needs both columns.", node.Id);
            }
            if (mappings.GroupBy(m => m.Field?.Trim()).Any(g => g.Count() > 1))
                yield return ValidationIssue.Error($"'{where}': a report question gets the application's answer from one question only.", node.Id);
        }

        protected static IEnumerable<ValidationIssue> ValidateDocument(ActionDocumentParams? document, WorkflowNode node, string where)
        {
            if (document == null)
                yield break;
            if (document.Mode is not (FieldModes.Hidden or FieldModes.Optional or FieldModes.Required))
                yield return ValidationIssue.Error($"'{where}': the document must be hidden, optional or required.", node.Id);
            if (document.Label?.Length > 100)
                yield return ValidationIssue.Error($"'{where}': the document label is too long (at most 100 characters).", node.Id);
            if (document.ReportFormId != null && string.IsNullOrWhiteSpace(document.ReportFormId))
                yield return ValidationIssue.Error($"'{where}': pick the report offered for download with the upload, or choose none.", node.Id);
        }

        private static bool IsLocalPath(string? value, string prefix)
        {
            if (string.IsNullOrWhiteSpace(value))
                return true;
            return value.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)
                && !value.StartsWith("//") && !value.StartsWith("/\\")
                && !value.Contains("..") && !value.Contains("://") && !value.Contains('\\')
                && !value.Any(char.IsWhiteSpace);
        }

        /// <summary>
        /// Shape of field updates only; whether the host allows the field and the value fits its type is checked when
        /// the update runs (the designer only offers fields the host allows).
        /// </summary>
        protected static IEnumerable<ValidationIssue> ValidateFieldUpdates(IEnumerable<FieldUpdate> updates, WorkflowNode node, string where)
        {
            foreach (var update in updates)
            {
                if (string.IsNullOrWhiteSpace(update.Field))
                    yield return ValidationIssue.Error($"'{where}': choose the field to set.", node.Id);
                else if (!FieldSources.IsKnown(update.Source))
                    yield return ValidationIssue.Error($"'{where}': '{update.Field}' has an unknown value source '{update.Source}'.", node.Id);
                else if (update.Source == FieldSources.Data && (update.Value?.ValueKind != JsonValueKind.String || string.IsNullOrWhiteSpace(update.Value.Value.GetString())))
                    yield return ValidationIssue.Error($"'{where}': '{update.Field}' needs the form field to copy (e.g. data.licenceNo).", node.Id);
                else if (update.Source is FieldSources.Now or FieldSources.Today && update.Offset is not null and not 0
                    && update.Unit is not ("hours" or "days" or "months" or "years"))
                    yield return ValidationIssue.Error($"'{where}': '{update.Field}' needs the unit to add (hours, days, months or years).", node.Id);
            }
        }
    }
}
