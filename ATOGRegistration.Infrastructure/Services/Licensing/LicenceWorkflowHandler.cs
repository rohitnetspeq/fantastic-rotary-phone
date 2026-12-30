using Microsoft.Extensions.Logging;
using ATOGRegistration.Licensing.Interfaces;
using ATOGRegistration.Licensing.Models.Dtos;
using ATOGRegistration.Licensing.Models.Enums;
using ATOGRegistration.Workflow.Interfaces;
using ATOGRegistration.Workflow.Models.Constants;
using ATOGRegistration.Workflow.Models.Dtos.Adapters;
using ATOGRegistration.Workflow.Models.Dtos.Notifications;
using ATOGRegistration.Workflow.Models.Enums;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace ATOGRegistration.Infrastructure.Services.Licensing
{
    /// <summary>
    /// Records licences / certificates and issues documents from the workflow, per service (Admin → Licences): when the
    /// application is finally approved, when its licence / certificate is marked generated, when the workflow finishes
    /// approved / completed, or when a given button is taken ("when fee X is paid": LicenceFeePaidHandler). Documents
    /// "with the licence" follow the licence. The printed details are fixed then (snapshot). Issuing is idempotent, so a
    /// certificate page that already asked for the number (to print it) gets the same licence. A renewal application
    /// that ends rejected, cancelled or withdrawn frees its licence for another renewal; a renewal applied with a
    /// separate renewal form is recorded under its licence's rules. Runs from workflow.statusChanged and
    /// workflow.actionTaken in the background worker (API).
    /// </summary>
    public class LicenceWorkflowHandler : IWorkflowEventHandler
    {
        // The workflow writes its enums (Status) as text
        private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web) { Converters = { new JsonStringEnumConverter() } };

        private readonly ILicensingService _licensing;
        private readonly IWorkflowQueryService _workflow;
        private readonly LicenceSnapshotBuilder _snapshots;
        private readonly LicenceDocumentIssuer _documents;
        private readonly ILogger<LicenceWorkflowHandler> _logger;

        public LicenceWorkflowHandler(ILicensingService licensing, IWorkflowQueryService workflow, LicenceSnapshotBuilder snapshots,
            LicenceDocumentIssuer documents, ILogger<LicenceWorkflowHandler> logger)
        {
            _licensing = licensing;
            _workflow = workflow;
            _snapshots = snapshots;
            _documents = documents;
            _logger = logger;
        }

        public bool Handles(string eventType) => eventType is OutboxEvents.StatusChanged or OutboxEvents.ActionTaken;

        public async Task HandleAsync(WorkflowOutboxEvent workflowEvent, CancellationToken cancellationToken = default)
        {
            string subjectId;
            string? actorId;
            string? actionKey = null;
            var moments = new List<LicenceIssueOn>();
            if (workflowEvent.EventType == OutboxEvents.ActionTaken)
            {
                var action = JsonSerializer.Deserialize<ActionTakenPayload>(workflowEvent.PayloadJson, Json);
                if (action == null || string.IsNullOrEmpty(action.SubjectId) || string.IsNullOrEmpty(action.ActionKey))
                    return;
                (subjectId, actorId, actionKey) = (action.SubjectId, action.ActorId, action.ActionKey);
                moments.Add(LicenceIssueOn.Action);
            }
            else
            {
                var change = Parse(workflowEvent.PayloadJson);
                if (change == null || string.IsNullOrEmpty(change.SubjectId))
                    return;
                if (change.Status is WfStatus.Rejected or WfStatus.Cancelled or WfStatus.Withdrawn)
                {
                    await _licensing.CancelRenewalAsync(change.SubjectId, cancellationToken);
                    return;
                }
                (subjectId, actorId) = (change.SubjectId, change.ActorId);
                moments.AddRange(Moments(change));
            }
            if (moments.Count == 0)
                return;

            var instance = await _workflow.GetInstanceBySubjectAsync(subjectId, cancellationToken);
            if (!instance.Success)
                return;
            var data = instance.Data!;
            // A renewal follows its licence's rules, also when the renewal form is an application type of its own
            var renews = await _licensing.GetRenewedByAsync(subjectId, cancellationToken)
                ?? await _licensing.GetAmendedByAsync(subjectId, cancellationToken);
            var serviceCode = renews?.ServiceCode ?? data.ServiceCode;
            var settings = await _licensing.GetSettingsAsync(serviceCode, cancellationToken);

            string? snapshot = null;
            if (settings is { IsActive: true } && moments.Contains(settings.IssueOn)
                && (settings.IssueOn != LicenceIssueOn.Action || string.Equals(settings.IssueActionKey, actionKey, StringComparison.Ordinal)))
            {
                snapshot = await _snapshots.BuildAsync(subjectId, cancellationToken);
                var issued = await _licensing.IssueAsync(new IssueLicenceRequest
                {
                    ServiceCode = settings.ServiceCode,
                    SubjectId = subjectId,
                    SubjectNumber = data.SubjectNumber,
                    HolderUserId = data.ApplicantUserId,
                    EarlierNumber = await _snapshots.ExistingNumberAsync(subjectId, settings.ExistingNumberField, cancellationToken),
                    SnapshotJson = snapshot
                }, actorId, cancellationToken);
                if (!issued.Success)
                    throw new InvalidOperationException($"The {settings.Name} of {data.SubjectNumber ?? subjectId} was not recorded: {issued.Message}");
                _logger.LogInformation("{Name} {Number} recorded for {Subject}", issued.Data!.Name, issued.Data.LicenceNumber, data.SubjectNumber ?? subjectId);
                moments.Add(LicenceIssueOn.WithLicence);
            }

            await _documents.IssueAsync(serviceCode, subjectId, data.SubjectNumber, data.ApplicantUserId, moments, actorId, actionKey,
                snapshotJson: snapshot, cancellationToken: cancellationToken);
        }

        public static WorkflowStatusChange? Parse(string payloadJson) => JsonSerializer.Deserialize<WorkflowStatusChange>(payloadJson, Json);

        /// <summary>The status change is the moment the service records its licence.</summary>
        public static bool IsIssueMoment(LicenceIssueOn issueOn, WorkflowStatusChange change) => Moments(change).Contains(issueOn);

        /// <summary>The issue moments a status change is (approved, generated, completed).</summary>
        public static IReadOnlyList<LicenceIssueOn> Moments(WorkflowStatusChange change)
        {
            var moments = new List<LicenceIssueOn>();
            if (change.IsApproved)
                moments.Add(LicenceIssueOn.FinalApproval);
            if (change.ActionKey == OutputKeys.Generated)
                moments.Add(LicenceIssueOn.Generated);
            if (change.Status is WfStatus.Completed or WfStatus.Approved)
                moments.Add(LicenceIssueOn.Completed);
            return moments;
        }
    }
}
