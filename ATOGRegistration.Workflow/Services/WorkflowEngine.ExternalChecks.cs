using Microsoft.Extensions.Logging;
using ATOGRegistration.Workflow.Interfaces.Adapters;
using ATOGRegistration.Workflow.Models.Constants;
using ATOGRegistration.Workflow.Models.Dtos;
using ATOGRegistration.Workflow.Models.Dtos.Graph;
using ATOGRegistration.Workflow.Models.Dtos.Runtime;
using ATOGRegistration.Workflow.Models.Entities;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace ATOGRegistration.Workflow.Services
{
    /// <summary>
    /// Buttons that check with an outside system first (ActionDefinition.ExternalCheck, the host's
    /// IWorkflowExternalChecks): a required check that fails refuses the action; what came back is recorded in the
    /// history and kept as reports.check_&lt;code&gt;.* for later conditions.
    /// </summary>
    public partial class WorkflowEngine
    {
        public const string ExternalCheckReportPrefix = "check_";

        private async Task RunExternalCheckAsync(RunContext run, utblWfTask task, WorkflowNode node, ActionDefinition action, WorkflowActor actor,
            CancellationToken cancellationToken)
        {
            if (action.ExternalCheck is not { Code.Length: > 0 } settings)
                return;
            var code = settings.Code.Trim();
            var name = _externalChecks?.List().FirstOrDefault(c => string.Equals(c.Code, code, StringComparison.OrdinalIgnoreCase))?.Name ?? code;

            WorkflowExternalCheckResult result;
            if (_externalChecks == null)
                result = WorkflowExternalCheckResult.Fail("Checks with outside systems are not set up on this site.");
            else
            {
                try
                {
                    result = await _externalChecks.RunAsync(new WorkflowExternalCheckContext
                    {
                        Code = code,
                        SubjectId = run.Instance.SubjectId,
                        SubjectNumber = run.Instance.SubjectNumber,
                        ServiceCode = run.Instance.Service?.Code ?? string.Empty,
                        ActorId = actor.UserId
                    }, cancellationToken);
                }
                catch (Exception ex) when (ex is not OperationCanceledException || !cancellationToken.IsCancellationRequested)
                {
                    _logger.LogError(ex, "External check {Check} failed for {Subject}", code, run.Instance.SubjectId);
                    result = WorkflowExternalCheckResult.Fail($"{name} could not be reached. Try again later.");
                }
            }

            if (!result.Ok && settings.Required)
                throw new WorkflowException(WorkflowErrorCode.Validation, $"{name}: {result.Message}");

            // Kept for later conditions (reports.check_<code>.*), with the outcome
            var kept = (JsonObject)result.Values.DeepClone();
            kept["ok"] = result.Ok;
            kept["message"] = result.Message;
            kept["checkedOn"] = DateTime.UtcNow.ToString("o");
            using (var document = JsonDocument.Parse(kept.ToJsonString()))
                run.State.Reports[ExternalCheckReportPrefix + code.ToLowerInvariant()] = document.RootElement.Clone();

            var values = string.Join(" · ", result.Values.Take(12).Select(v => $"{v.Key}: {Text(v.Value)}"));
            AddAudit(run, AuditEvents.ExternalChecked, task, node.Id, node.Id, null,
                $"{name}: {(string.IsNullOrWhiteSpace(result.Message) ? (result.Ok ? "confirmed" : "not confirmed") : result.Message)}",
                values.Length == 0 ? null : values.Length > 1900 ? values[..1900] + "…" : values);
        }

        private static string Text(JsonNode? value) =>
            value is JsonValue v && v.TryGetValue<string>(out var s) ? s : value?.ToJsonString() ?? "—";
    }
}
