using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using ATOGRegistration.Application.Interfaces.Master;
using ATOGRegistration.Infrastructure.Data;
using ATOGRegistration.Payment.Interfaces;
using ATOGRegistration.Payment.Models.Enums;
using ATOGRegistration.Workflow.Interfaces;
using ATOGRegistration.Workflow.Models.Constants;
using ATOGRegistration.Workflow.Models.Dtos.Runtime;
using ATOGRegistration.Workflow.Models.Enums;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace ATOGRegistration.Infrastructure.Services.Licensing
{
    /// <summary>
    /// What a licence / certificate prints, fixed when it is recorded (utblLicLicences.SnapshotJson), the same for every
    /// service: the application (number, type, submitted on), the form's answers (data), the officers' actions
    /// (approvals: action, officer, when, remarks), who approved it finally
    /// (finalApproval: their signature and stamp are printed), the fees paid (purpose, amount, when, how, reference) and the latest
    /// answers of each officer report form (reports: form id → answers; reportTitles: form id → name), and the texts
    /// of choice answers as the forms showed them (labels, reportLabels: AnswerLabels, for "| label"). Each service's
    /// document view or template picks what it prints from it.
    /// </summary>
    public class LicenceSnapshotBuilder
    {
        private readonly ApplicationDbContext _dbContext;
        private readonly IWorkflowQueryService _workflow;
        // Resolved when needed: the payment service calls LicenceFeePaidHandler, which uses this builder
        private readonly IServiceProvider _services;

        public LicenceSnapshotBuilder(ApplicationDbContext dbContext, IWorkflowQueryService workflow, IServiceProvider services)
        {
            _dbContext = dbContext;
            _workflow = workflow;
            _services = services;
        }

        public async Task<string> BuildAsync(string subjectId, CancellationToken cancellationToken = default)
        {
            var application = await _dbContext.utblFormBuilderApplications.AsNoTracking()
                .Where(a => a.Id == subjectId)
                .Select(a => new { a.ApplicationNumber, a.ApplicationType, a.SubmittedOn, a.Name })
                .FirstOrDefaultAsync(cancellationToken);
            var submission = await _dbContext.utblFormBuilderFormSubmissions.AsNoTracking()
                .Where(s => s.ApplicationId == subjectId)
                .OrderByDescending(s => s.LastModifiedOn ?? s.SubmittedOn)
                .Select(s => new { s.DataJson, s.FormDefinitionId })
                .FirstOrDefaultAsync(cancellationToken);

            var timeline = await _workflow.GetTimelineAsync(subjectId, cancellationToken);
            var approvals = timeline
                .Where(e => e.EventType == AuditEvents.Action && e.ActorType == WfActorType.Official)
                .OrderBy(e => e.PerformedOn)
                .Select(Approval)
                .ToList();
            var instance = (await _workflow.GetInstanceBySubjectAsync(subjectId, cancellationToken)).Data;
            var finalApproval = FinalApproval(timeline, instance?.ApprovedById, instance?.ApprovedOn);

            var fees = (await _services.GetRequiredService<IPaymentService>().GetForSubjectAsync(subjectId, cancellationToken))
                .Where(p => p.Status == PayStatus.Success)
                .OrderBy(p => p.CompletedOn)
                .Select(p => new JsonObject
                {
                    ["purpose"] = p.Purpose,
                    ["amount"] = p.Amount,
                    ["paidOn"] = p.CompletedOn,
                    ["mode"] = p.IsOffline ? "Bank (challan)" : p.PaymentMode ?? "Online",
                    ["reference"] = p.IsOffline ? p.BankReference : p.GatewayPaymentId ?? p.OrderId,
                    ["challan"] = p.ChallanNumber
                })
                .ToList();

            // The latest answers of each report form officers filled (e.g. the valuation table)
            var reports = new JsonObject();
            var reportTitles = new JsonObject();
            foreach (var entry in timeline.Where(e => e.StageForm != null && !string.IsNullOrWhiteSpace(e.StageForm.FormId)).OrderBy(e => e.PerformedOn).ThenBy(e => e.Id))
            {
                reports[entry.StageForm!.FormId] = Parse(entry.StageForm.DataJson);
                if (!string.IsNullOrWhiteSpace(entry.StageForm.Title))
                    reportTitles[entry.StageForm.FormId] = entry.StageForm.Title;
            }
            // The forms' questions (choice texts) and, untitled at the step, a report form's own name (templates read reports.<name>)
            var formIds = reports.Select(r => r.Key).ToList();
            if (!string.IsNullOrEmpty(submission?.FormDefinitionId))
                formIds.Add(submission.FormDefinitionId);
            var forms = formIds.Count == 0 ? new Dictionary<string, (string Name, string Schema)>()
                : (await _dbContext.utblFormBuilderFormDefinitions.AsNoTracking()
                    .Where(f => formIds.Contains(f.Id)).Select(f => new { f.Id, f.Name, f.SchemaJson }).ToListAsync(cancellationToken))
                    .ToDictionary(f => f.Id, f => (f.Name, Schema: f.SchemaJson));
            foreach (var id in reports.Select(r => r.Key).Where(id => !reportTitles.ContainsKey(id) && forms.ContainsKey(id)).ToList())
                reportTitles[id] = forms[id].Name;

            var masters = _services.GetRequiredService<IMasterListService>();
            var data = Parse(submission?.DataJson);
            var labels = submission != null && forms.TryGetValue(submission.FormDefinitionId, out var applicationForm)
                ? await AnswerLabels.BuildAsync(applicationForm.Schema, data, masters, cancellationToken)
                : new JsonObject();
            var reportLabels = new JsonObject();
            foreach (var (formId, answers) in reports)
                if (forms.TryGetValue(formId, out var reportForm))
                    reportLabels[formId] = await AnswerLabels.BuildAsync(reportForm.Schema, answers, masters, cancellationToken);

            var snapshot = new JsonObject
            {
                ["applicationNumber"] = application?.ApplicationNumber,
                ["applicationType"] = application?.ApplicationType,
                ["applicantName"] = application?.Name,
                ["submittedOn"] = application?.SubmittedOn,
                ["data"] = data,
                ["labels"] = labels,
                ["approvals"] = new JsonArray(approvals.Cast<JsonNode?>().ToArray()),
                ["finalApproval"] = finalApproval == null ? null : Approval(finalApproval),
                ["fees"] = new JsonArray(fees.Cast<JsonNode?>().ToArray()),
                ["reports"] = reports,
                ["reportTitles"] = reportTitles,
                ["reportLabels"] = reportLabels
            };
            return snapshot.ToJsonString();
        }

        /// <summary>
        /// The number of a licence issued before this system, from the form question the service names
        /// (utblLicSettings.ExistingNumberField), when answered; null otherwise (a new number is given).
        /// </summary>
        public async Task<string?> ExistingNumberAsync(string subjectId, string? field, CancellationToken cancellationToken = default)
        {
            if (string.IsNullOrWhiteSpace(field))
                return null;
            var dataJson = await _dbContext.utblFormBuilderFormSubmissions.AsNoTracking()
                .Where(s => s.ApplicationId == subjectId)
                .OrderByDescending(s => s.LastModifiedOn ?? s.SubmittedOn)
                .Select(s => s.DataJson)
                .FirstOrDefaultAsync(cancellationToken);
            var value = Parse(dataJson) is JsonObject data ? data[field.Trim()] : null;
            var text = value is JsonValue v && v.TryGetValue<string>(out var s) ? s : value?.ToString();
            return string.IsNullOrWhiteSpace(text) ? null : text.Trim();
        }

        /// <summary>
        /// The officer's action that finally approved the application: the approver's nearest to the approval, not simply
        /// the last one (an officer may only generate the certificate afterwards). When the approval came with something
        /// else (e.g. the applicant's payment), the last officer's action before it; not approved: the last one.
        /// </summary>
        public static TimelineEntryDto? FinalApproval(IEnumerable<TimelineEntryDto> timeline, string? approvedById, DateTime? approvedOn)
        {
            var actions = timeline.Where(e => e.EventType == AuditEvents.Action && e.ActorType == WfActorType.Official)
                .OrderBy(e => e.PerformedOn).ThenBy(e => e.Id).ToList();
            if (approvedOn is not { } approved)
                return actions.LastOrDefault();
            return actions.Where(e => !string.IsNullOrEmpty(approvedById) && e.ActorId == approvedById)
                    .MinBy(e => (e.PerformedOn - approved).Duration())
                // The action is written a moment after the approval
                ?? actions.LastOrDefault(e => e.PerformedOn <= approved.AddSeconds(5))
                ?? actions.LastOrDefault();
        }

        private static JsonObject Approval(TimelineEntryDto e) => new()
        {
            ["step"] = e.FromNodeId,
            ["action"] = e.ActionLabel,
            ["by"] = e.ActorName,
            ["byId"] = e.ActorId,
            ["on"] = e.PerformedOn,
            ["remarks"] = e.Remarks
        };

        private static JsonNode? Parse(string? json)
        {
            if (string.IsNullOrWhiteSpace(json))
                return new JsonObject();
            try
            {
                return JsonNode.Parse(json);
            }
            catch (JsonException)
            {
                return new JsonObject();
            }
        }
    }
}
