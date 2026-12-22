using ATOGRegistration.Workflow.Interfaces;
using ATOGRegistration.Workflow.Models.Constants;
using ATOGRegistration.Workflow.Models.Dtos.Definitions;
using ATOGRegistration.Workflow.Models.Dtos.Graph;
using ATOGRegistration.Workflow.Models.Enums;
using System.Globalization;
using System.Text.Json;

namespace ATOGRegistration.Workflow.Services.Handlers
{
    /// <summary>
    /// Waits a number of days (objection period, notice period), counted from arrival or from the latest of some date
    /// fields. Moves on along "elapsed" by itself (background worker); chosen officers may end it early with its early
    /// actions (e.g. "Record objection").
    /// </summary>
    public class WaitPeriodHandler : WorkflowNodeHandlerBase
    {
        public const int MaxDays = 3650;

        private static readonly string[] DateFormats = { "dd/MM/yyyy", "dd-MM-yyyy", "dd/MM/yyyy HH:mm:ss", "dd-MM-yyyy HH:mm:ss" };

        public override string NodeType => NodeTypes.WaitPeriod;

        public override NodeDescriptor Describe() => new()
        {
            Type = NodeType,
            Label = "Waiting Period",
            Category = "Logic",
            Icon = "fa-calendar-days",
            Description = "Waits a number of days, e.g. a 20-day objection period, counted from arrival or from date fields. "
                + "Chosen officers may end it early, e.g. to record an objection.",
            StaticOutputs = { OutputKeys.Elapsed }
        };

        public override IReadOnlyList<ActionDefinition> GetActions(WorkflowNode node) => ReadParams<WaitPeriodParams>(node).Actions;

        public override IReadOnlyList<string> GetOutputs(WorkflowNode node) =>
            new[] { OutputKeys.Elapsed }.Concat(GetActions(node).Select(a => a.Key)).ToList();

        public override IEnumerable<ValidationIssue> Validate(WorkflowNode node, CompiledWorkflow workflow)
        {
            var p = ReadParams<WaitPeriodParams>(node);

            if (p.Days is < 1 or > MaxDays)
                yield return ValidationIssue.Error($"'{node.Name}': the period must be 1 to {MaxDays} days.", node.Id);
            if (p.CountFrom is not (WaitPeriodStarts.Arrival or WaitPeriodStarts.Fields))
                yield return ValidationIssue.Error($"'{node.Name}': choose where the period counts from.", node.Id);
            if (p.CountFrom == WaitPeriodStarts.Fields)
            {
                if (p.DateFields.Count == 0)
                    yield return ValidationIssue.Error($"'{node.Name}': choose the date field(s) the period counts from.", node.Id);
                foreach (var field in p.DateFields.Where(f => !IsDatePath(f)))
                    yield return ValidationIssue.Error($"'{node.Name}': '{field}' must be a form field (data.…), a report field (reports.…) or an application field (subject.…).", node.Id);
            }
            if (!WaitForEventHandler.WaitStatuses.Contains(p.WaitStatus))
                yield return ValidationIssue.Error($"'{node.Name}': choose the status shown while waiting.", node.Id);

            if (p.Actions.Count == 0)
                yield break;

            foreach (var issue in ValidateAssignment(p.Assign, node, workflow))
                yield return issue;

            var keys = new HashSet<string>(StringComparer.Ordinal);
            foreach (var action in p.Actions)
            {
                var label = string.IsNullOrWhiteSpace(action.Label) ? action.Key : action.Label;
                if (string.IsNullOrWhiteSpace(action.Key) || string.IsNullOrWhiteSpace(action.Label))
                    yield return ValidationIssue.Error($"'{node.Name}': every early action needs a key and a label.", node.Id);
                if (!string.IsNullOrWhiteSpace(action.Key) && (action.Key == OutputKeys.Elapsed || !keys.Add(action.Key)))
                    yield return ValidationIssue.Error($"'{node.Name}': early action key '{action.Key}' is duplicated or reserved.", node.Id);
                if (action.Kind != ActionKinds.Wired)
                    yield return ValidationIssue.Error($"'{node.Name}': early action '{label}' must lead to a step (draw its arrow).", node.Id);
                if (action.FormId != null && string.IsNullOrWhiteSpace(action.FormId))
                    yield return ValidationIssue.Error($"'{node.Name}': '{label}' has its own form, but no report form is chosen.", node.Id);
                else if (action.StageFormMode is FieldModes.Optional or FieldModes.Required && string.IsNullOrWhiteSpace(action.FormId))
                    yield return ValidationIssue.Error($"'{node.Name}': '{label}' can only ask for its own form here (a waiting period has no step form).", node.Id);
                if (!FieldModes.IsKnown(action.StageFormMode))
                    yield return ValidationIssue.Error($"'{node.Name}': '{label}' form must be hidden, optional or required.", node.Id);
                if (!FieldModes.IsKnown(action.RemarksMode))
                    yield return ValidationIssue.Error($"'{node.Name}': '{label}' remarks must be hidden, optional or required.", node.Id);
                foreach (var issue in ValidateDocument(action.Document, node, $"{node.Name} → {label}"))
                    yield return issue;
                foreach (var issue in ValidateCustom(action.Custom, node, $"{node.Name} → {label}"))
                    yield return issue;
                foreach (var issue in ValidateFieldUpdates(action.SetFields, node, $"{node.Name} → {label}"))
                    yield return issue;
                foreach (var issue in ValidatePickNextOfficer(action, node, workflow))
                    yield return issue;
                foreach (var issue in ValidateOtp(action, node))
                    yield return issue;
            }
        }

        public override async Task<NodeResult> EnterAsync(INodeExecutionContext context)
        {
            var settings = context.GetParams<WaitPeriodParams>();
            var start = await StartAsync(settings, DateTime.UtcNow, context.ResolveAsync);
            var ends = start?.AddDays(settings.Days);

            // A period counted from dates long past is already over
            if (ends <= DateTime.UtcNow)
                return NodeResult.Continue(OutputKeys.Elapsed);

            var early = settings.Actions.Count > 0;
            await context.CreateTaskAsync(new TaskSpec
            {
                TaskType = early ? WfTaskType.Official : WfTaskType.External,
                Assign = early ? settings.Assign : null,
                AssignToApplicant = false,
                IsTimer = true,
                ElapsesOn = ends
            });
            return NodeResult.Wait(settings.WaitStatus);
        }

        /// <summary>
        /// When the period starts (UTC): arrival, or the latest of the date fields once every one of them is filled in
        /// (null until then).
        /// </summary>
        public static async Task<DateTime?> StartAsync(WaitPeriodParams settings, DateTime arrivalUtc, Func<string, Task<JsonElement?>> resolve)
        {
            if (settings.CountFrom != WaitPeriodStarts.Fields)
                return arrivalUtc;
            if (settings.DateFields.Count == 0)
                return null;

            DateTime? latest = null;
            foreach (var path in settings.DateFields)
            {
                if (!TryReadDate(await resolve(path), out var date))
                    return null;
                if (latest == null || date > latest)
                    latest = date;
            }
            return latest;
        }

        /// <summary>
        /// A date value as UTC. A date without a time ("2026-11-01", "01/11/2026") is the start of that day on the server's
        /// calendar, like the "today" field source.
        /// </summary>
        public static bool TryReadDate(JsonElement? value, out DateTime utc)
        {
            utc = default;
            if (value is not { ValueKind: JsonValueKind.String } element)
                return false;
            var text = element.GetString();
            if (string.IsNullOrWhiteSpace(text))
                return false;

            const DateTimeStyles styles = DateTimeStyles.AssumeLocal | DateTimeStyles.AdjustToUniversal;
            return DateTime.TryParseExact(text.Trim(), DateFormats, CultureInfo.InvariantCulture, styles, out utc)
                || DateTime.TryParse(text, CultureInfo.InvariantCulture, styles, out utc);
        }

        private static bool IsDatePath(string? path) =>
            !string.IsNullOrWhiteSpace(path)
            && (path.StartsWith("data.", StringComparison.Ordinal) || path.StartsWith("subject.", StringComparison.Ordinal) || path.StartsWith("reports.", StringComparison.Ordinal))
            && path.Length > path.IndexOf('.') + 1;
    }
}
