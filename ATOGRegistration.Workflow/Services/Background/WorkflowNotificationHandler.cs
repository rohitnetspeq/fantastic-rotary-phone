using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using ATOGRegistration.Workflow.Data;
using ATOGRegistration.Workflow.Interfaces;
using ATOGRegistration.Workflow.Interfaces.Adapters;
using ATOGRegistration.Workflow.Models.Constants;
using ATOGRegistration.Workflow.Models.Dtos.Adapters;
using ATOGRegistration.Workflow.Models.Dtos.Notifications;
using ATOGRegistration.Workflow.Models.Enums;

using ATOGRegistration.Workflow.Services.Directory;

namespace ATOGRegistration.Workflow.Services.Background
{
    /// <summary>
    /// Built-in event handler: decides who should hear about a workflow event and what to tell them,
    /// then hands the message to the host's IWorkflowNotifier (does nothing when the host has none).
    /// </summary>
    public class WorkflowNotificationHandler : IWorkflowEventHandler
    {
        private static readonly string[] HandledEvents =
            { OutboxEvents.TaskCreated, OutboxEvents.TaskOverdue, OutboxEvents.StatusChanged, OutboxEvents.Notify, OutboxEvents.Message };

        private readonly WorkflowDbContext _db;
        private readonly PostingAwareDirectory _directory;
        private readonly WorkflowPeople _people;
        private readonly IWorkflowNotifier? _notifier;
        private readonly WorkflowWorkerOptions _options;
        private readonly ILogger<WorkflowNotificationHandler> _logger;

        public WorkflowNotificationHandler(
            WorkflowDbContext db,
            PostingAwareDirectory directory,
            WorkflowPeople people,
            IEnumerable<IWorkflowNotifier> notifiers,
            IOptions<WorkflowWorkerOptions> options,
            ILogger<WorkflowNotificationHandler> logger)
        {
            _db = db;
            _directory = directory;
            _people = people;
            _notifier = notifiers.LastOrDefault();
            _options = options.Value;
            _logger = logger;
        }

        public bool Handles(string eventType) => _notifier != null && HandledEvents.Contains(eventType);

        public async Task HandleAsync(WorkflowOutboxEvent workflowEvent, CancellationToken cancellationToken = default)
        {
            var notification = workflowEvent.EventType switch
            {
                OutboxEvents.TaskCreated or OutboxEvents.TaskOverdue => await ForTaskAsync(workflowEvent, cancellationToken),
                OutboxEvents.StatusChanged => await ForStatusAsync(workflowEvent, cancellationToken),
                OutboxEvents.Notify => await ForNotifyStepAsync(workflowEvent, cancellationToken),
                OutboxEvents.Message => await ForMessageAsync(workflowEvent, cancellationToken),
                _ => null
            };

            if (notification == null)
                return;
            // Contacts answered in the form are told even when no account is
            if (notification.Recipients.Count == 0 && notification.Contacts.Count == 0)
            {
                _logger.LogWarning("Workflow notification {EventId} ({EventType}) for application {Subject} has nobody to tell",
                    workflowEvent.Id, workflowEvent.EventType, notification.SubjectNumber ?? notification.SubjectId);
                return;
            }

            notification.EventId = workflowEvent.Id;
            notification.EventType = workflowEvent.EventType;
            await _notifier!.SendAsync(notification, cancellationToken);
        }

        // ------------------------------------------------------------------ builders

        private async Task<WorkflowNotification?> ForTaskAsync(WorkflowOutboxEvent workflowEvent, CancellationToken cancellationToken)
        {
            var payload = WorkflowJson.Deserialize<TaskEventPayload>(workflowEvent.PayloadJson);
            if (payload == null)
                return null;

            // The task may have been completed or picked up since the event was queued
            var task = await _db.utblWfTasks.AsNoTracking()
                .Where(t => t.Id == payload.TaskId)
                .Select(t => new { t.Status, t.AssignedToId, t.ClaimedById, t.Remarks })
                .FirstOrDefaultAsync(cancellationToken);
            if (task == null || task.Status is not (WfTaskStatus.Pending or WfTaskStatus.Claimed))
                return null;

            var overdue = workflowEvent.EventType == OutboxEvents.TaskOverdue;
            var number = Number(payload.SubjectNumber);
            var step = payload.NodeName ?? "the current step";
            var due = payload.DueOn?.ToString("dd MMM yyyy HH:mm") + " UTC";
            var notification = await NewAsync(payload.InstanceId, payload.SubjectId, payload.SubjectNumber, cancellationToken);
            notification.TaskId = payload.TaskId;
            notification.StepName = payload.NodeName;

            switch (payload.TaskType)
            {
                case WfTaskType.Applicant or WfTaskType.External:
                    // New applicant tasks are announced by the status change; only remind when overdue
                    if (!overdue)
                        return null;
                    notification.ToApplicant = true;
                    notification.Title = $"Reminder: action needed on application {number}";
                    notification.Message = payload.TaskType == WfTaskType.External
                        ? $"Application {number} is waiting for you: {step} (due {due})."
                        : $"Application {number} is waiting for your correction (due {due}).";
                    notification.Recipients = await UsersAsync(new[] { task.AssignedToId }, cancellationToken);
                    return notification;

                case WfTaskType.Consult:
                    notification.Title = overdue
                        ? $"Overdue: remarks requested on application {number}"
                        : $"Application {number} has been marked to you for remarks";
                    notification.Message = overdue
                        ? $"Your remarks on application {number} were due on {due}."
                        : $"Your remarks are requested on application {number} at {step}." + RemarksLine(task.Remarks);
                    notification.Recipients = await UsersAsync(new[] { task.AssignedToId }, cancellationToken);
                    return notification;

                default:
                    notification.Title = overdue
                        ? $"Overdue: application {number} at {step}"
                        : $"Application {number} is waiting at {step}";
                    notification.Message = overdue
                        ? $"Application {number} has been waiting at {step} since its due date ({due})."
                        : $"Application {number} is waiting for action at {step}.";
                    notification.Recipients = await OfficersAsync(task.AssignedToId ?? task.ClaimedById, payload, cancellationToken);
                    return notification;
            }
        }

        private async Task<WorkflowNotification?> ForStatusAsync(WorkflowOutboxEvent workflowEvent, CancellationToken cancellationToken)
        {
            var change = WorkflowJson.Deserialize<WorkflowStatusChange>(workflowEvent.PayloadJson);
            if (change == null)
                return null;

            var notification = await NewAsync(change.InstanceId, change.SubjectId, null, cancellationToken);
            var number = Number(notification.SubjectNumber);
            notification.StepName = change.StageName;
            notification.ToApplicant = true;

            (notification.Title, notification.Message) = change.Status switch
            {
                WfStatus.ReturnedToApplicant => ($"Application {number} returned for correction",
                    $"Application {number} has been returned to you for correction." + RemarksLine(change.Remarks)),
                WfStatus.OnHold => ($"Application {number} put on hold",
                    $"Application {number} has been put on hold. Please make the requested changes and resubmit it." + RemarksLine(change.Remarks)),
                WfStatus.PendingWithApplicant => ($"Application {number} needs your action",
                    $"Application {number} is waiting for you at \"{change.StageName}\". Please complete this step." + RemarksLine(change.Remarks)),
                WfStatus.ApprovedPaymentPending => ($"Application {number} approved – payment required",
                    $"Application {number} has been approved. Payment is required to continue."),
                WfStatus.Approved or WfStatus.Completed => ($"Application {number} approved",
                    $"Application {number} has been approved." + RemarksLine(change.Remarks)),
                WfStatus.Rejected => ($"Application {number} rejected",
                    $"Application {number} has been rejected." + RemarksLine(change.Remarks)),
                _ => (string.Empty, string.Empty)
            };
            if (notification.Title.Length == 0)
                return null;

            var applicantId = await _db.utblWfInstances.AsNoTracking()
                .Where(i => i.Id == change.InstanceId)
                .Select(i => i.ApplicantUserId)
                .FirstOrDefaultAsync(cancellationToken);

            // People are not told about their own actions
            if (applicantId == change.ActorId)
                return null;

            notification.Recipients = await UsersAsync(new[] { applicantId }, cancellationToken);
            return notification;
        }

        private async Task<WorkflowNotification?> ForNotifyStepAsync(WorkflowOutboxEvent workflowEvent, CancellationToken cancellationToken)
        {
            var payload = WorkflowJson.Deserialize<NotifyEventPayload>(workflowEvent.PayloadJson);
            if (payload == null)
                return null;

            var notification = await NewAsync(payload.Id, payload.SubjectId, payload.SubjectNumber, cancellationToken);
            var values = await NotifyValuesAsync(payload, notification, cancellationToken);
            notification.Title = NotifyFillIns.Fill(string.IsNullOrWhiteSpace(payload.Subject) ? "Update on application {number}" : payload.Subject, values);
            notification.Message = NotifyFillIns.Fill(payload.Message, values);
            notification.Channels = payload.Channels;
            notification.SmsText = string.IsNullOrWhiteSpace(payload.SmsText) ? null : NotifyFillIns.Fill(payload.SmsText, values, max: 30);
            notification.SmsTemplateId = payload.SmsTemplateId;

            var to = payload.To.Count > 0 ? payload.To : new List<string> { payload.Recipients };
            var recipients = new List<WorkflowUser>();
            WorkflowUser? applicant = null;
            foreach (var kind in to.Distinct())
            {
                switch (kind)
                {
                    case NotifyRecipients.Applicant:
                        notification.ToApplicant = true;
                        applicant = await ApplicantAsync(payload, notification, cancellationToken);
                        if (applicant != null)
                            recipients.Add(applicant);
                        break;
                    case NotifyRecipients.Actor:
                        recipients.AddRange(await UsersAsync(new[] { payload.ActorId }, cancellationToken));
                        break;
                    case NotifyRecipients.NextOfficer:
                        recipients.AddRange(await NextOfficersAsync(workflowEvent, payload.Id, cancellationToken));
                        break;
                    case NotifyRecipients.StepOfficer:
                        recipients.AddRange(await StepOfficerAsync(payload.Id, payload.StepNodeId, cancellationToken));
                        break;
                    case NotifyRecipients.Role:
                        recipients.AddRange(await RoleUsersAsync(payload, cancellationToken));
                        break;
                    case NotifyRecipients.User:
                        recipients.AddRange(await UsersAsync(new[] { payload.UserId }, cancellationToken));
                        break;
                    case NotifyRecipients.PreviousOfficer:
                        recipients.AddRange(await UsersAsync(new[] { payload.PreviousOfficerId }, cancellationToken));
                        break;
                }
            }

            // The person who acted is told only when chosen (not as one of a role, the next officer or an earlier step's);
            // the applicant is chosen as such (e.g. told of their own submission, or a VLE filing for a citizen), and so is
            // the officer who had it before (who transferred or sent it back themselves)
            var actorChosen = to.Contains(NotifyRecipients.Actor)
                || (to.Contains(NotifyRecipients.PreviousOfficer) && payload.PreviousOfficerId == payload.ActorId);
            notification.Recipients = recipients
                .Where(u => !string.IsNullOrEmpty(u.UserId) && (u == applicant || u.UserId != payload.ActorId || actorChosen))
                .OrderBy(u => u == applicant ? 0 : 1) // the applicant's entry carries the form's contact
                .GroupBy(u => u.UserId).Select(g => g.First())
                .ToList();
            return notification;
        }

        /// <summary>
        /// The applicant as the step tells them: the account that filed the application, with the mobile, email and name
        /// answered in the form when the step names those questions (NotifyApplicantContact says whether the account's
        /// are used too). Form contacts without an account to carry them go to <see cref="WorkflowNotification.Contacts"/>.
        /// </summary>
        private async Task<WorkflowUser?> ApplicantAsync(NotifyEventPayload payload, WorkflowNotification notification, CancellationToken cancellationToken)
        {
            var account = (await UsersAsync(new[] { payload.ApplicantUserId }, cancellationToken)).FirstOrDefault();
            if (!payload.ApplicantFromForm)
                return account;

            var mobile = Mobile(payload.ApplicantMobile);
            var email = Email(payload.ApplicantEmail);
            var name = string.IsNullOrWhiteSpace(payload.ApplicantName) ? null : payload.ApplicantName.Trim();
            var mode = string.IsNullOrWhiteSpace(payload.ApplicantContact) ? NotifyApplicantContact.FormFirst : payload.ApplicantContact;

            if (account == null || mode == NotifyApplicantContact.Both)
            {
                if (mobile != null || email != null)
                    notification.Contacts.Add(new NotifyContact { Name = name ?? account?.DisplayName, Email = email, Phone = mobile });
                return account;
            }

            var formOnly = mode == NotifyApplicantContact.FormOnly;
            return new WorkflowUser
            {
                UserId = account.UserId,
                DisplayName = name ?? account.DisplayName,
                Email = email ?? (formOnly ? null : account.Email),
                Phone = mobile,
                AccountContact = !formOnly
            };
        }

        private static string? Mobile(string? value)
        {
            var digits = new string((value ?? string.Empty).Where(char.IsDigit).ToArray());
            return digits.Length >= 10 ? value!.Trim() : null;
        }

        private static string? Email(string? value)
        {
            var text = value?.Trim();
            return text is { Length: > 3 } && text.IndexOf('@') > 0 && !text.Contains(' ') ? text : null;
        }

        /// <summary>What a Notify step's texts can say: the step's values, the application, who acted and the latest booking.</summary>
        private async Task<Dictionary<string, string?>> NotifyValuesAsync(NotifyEventPayload payload, WorkflowNotification notification,
            CancellationToken cancellationToken)
        {
            var values = new Dictionary<string, string?>(payload.Values ?? new(), StringComparer.OrdinalIgnoreCase)
            {
                [NotifyFillIns.Number] = Number(notification.SubjectNumber),
                [NotifyFillIns.Service] = notification.ServiceName,
                [NotifyFillIns.Actor] = payload.ActorName,
                [NotifyFillIns.Action] = payload.ActionLabel,
                [NotifyFillIns.Remarks] = payload.Remarks,
                [NotifyFillIns.Date] = NotifyFillIns.DateText(DateTime.Now)
            };
            var texts = string.Concat(payload.Subject, payload.Message, payload.SmsText);
            if (texts.Contains("{" + NotifyFillIns.Applicant + "}", StringComparison.OrdinalIgnoreCase))
                values[NotifyFillIns.Applicant] = !string.IsNullOrWhiteSpace(payload.ApplicantName) ? payload.ApplicantName.Trim()
                    : string.IsNullOrEmpty(payload.ApplicantUserId) ? null
                    : (await _people.GetAsync(payload.ApplicantUserId, cancellationToken))?.DisplayName;
            if (texts.Contains("{" + NotifyFillIns.AppointmentPrefix, StringComparison.OrdinalIgnoreCase))
            {
                var booking = await _db.utblWfAppointments.AsNoTracking()
                    .Where(a => a.InstanceId == payload.Id && a.CancelledOn == null)
                    .OrderByDescending(a => a.BookedOn)
                    .FirstOrDefaultAsync(cancellationToken);
                if (booking != null)
                {
                    values[NotifyFillIns.AppointmentPrefix + "date"] = NotifyFillIns.DateText(booking.StartsOn);
                    values[NotifyFillIns.AppointmentPrefix + "time"] = booking.WholeDay ? null : booking.StartsOn.ToString("hh:mm tt", System.Globalization.CultureInfo.InvariantCulture);
                    values[NotifyFillIns.AppointmentPrefix + "title"] = booking.Title;
                    values[NotifyFillIns.AppointmentPrefix + "officer"] = booking.OfficerName;
                }
            }
            return values;
        }

        /// <summary>
        /// The officer the application went to: the officer task the same operation created after the Notify step (the
        /// next step's), its holder or else its pool; on an "also do" arrow (no new task) the officer task open now.
        /// </summary>
        private async Task<List<WorkflowUser>> NextOfficersAsync(WorkflowOutboxEvent workflowEvent, Guid instanceId, CancellationToken cancellationToken)
        {
            var officerTasks = _db.utblWfTasks.AsNoTracking()
                .Where(t => t.InstanceId == instanceId && t.TaskType == WfTaskType.Official && t.ParentTaskId == null);
            // Same operation: queued just before the task; a later step's task (e.g. after the applicant) is not it
            var until = workflowEvent.CreatedOn.AddMinutes(1);
            var task = await officerTasks
                    .Where(t => t.CreatedOn >= workflowEvent.CreatedOn && t.CreatedOn <= until)
                    .OrderBy(t => t.CreatedOn)
                    .FirstOrDefaultAsync(cancellationToken)
                ?? await officerTasks
                    .Where(t => t.Status == WfTaskStatus.Pending || t.Status == WfTaskStatus.Claimed || t.Status == WfTaskStatus.Waiting)
                    .OrderByDescending(t => t.CreatedOn)
                    .FirstOrDefaultAsync(cancellationToken);
            if (task == null)
                return new List<WorkflowUser>();

            var holder = task.AssignedToId ?? task.ClaimedById ?? (task.Status == WfTaskStatus.Completed ? task.CompletedById : null);
            if (!string.IsNullOrEmpty(holder))
                return await UsersAsync(new[] { holder }, cancellationToken);

            var users = await _directory.FindEligibleUsersAsync(WorkflowEngine.RuleFromTask(task), WorkflowEngine.ZoneFromTask(task), cancellationToken);
            return users.Take(Math.Max(1, _options.MaxPoolRecipients)).ToList();
        }

        /// <summary>The officer who last acted at an earlier step; else the one who has it there now.</summary>
        private async Task<List<WorkflowUser>> StepOfficerAsync(Guid instanceId, string? nodeId, CancellationToken cancellationToken)
        {
            if (string.IsNullOrEmpty(nodeId))
                return new List<WorkflowUser>();
            var tasks = await _db.utblWfTasks.AsNoTracking()
                .Where(t => t.InstanceId == instanceId && t.NodeId == nodeId && t.TaskType == WfTaskType.Official && t.ParentTaskId == null)
                .OrderByDescending(t => t.CompletedOn ?? t.CreatedOn)
                .Select(t => new { t.Status, t.CompletedById, t.AssignedToId, t.ClaimedById })
                .ToListAsync(cancellationToken);
            var officer = tasks.Where(t => t.Status == WfTaskStatus.Completed).Select(t => t.CompletedById).FirstOrDefault(id => !string.IsNullOrEmpty(id))
                ?? tasks.Select(t => t.AssignedToId ?? t.ClaimedById).FirstOrDefault(id => !string.IsNullOrEmpty(id));
            return await UsersAsync(new[] { officer }, cancellationToken);
        }

        /// <summary>Users with the roles / permission; with a jurisdiction level, only those covering the application there.</summary>
        private async Task<List<WorkflowUser>> RoleUsersAsync(NotifyEventPayload payload, CancellationToken cancellationToken)
        {
            var rule = await _directory.Jurisdictions.AtLevelAsync(new AssignmentRule
            {
                Roles = payload.Roles,
                PermissionKey = payload.Permission,
                ZoneLevel = payload.ZoneLevel
            }, payload.JurisdictionLevel, cancellationToken);

            var zone = new ZoneRef();
            if (!string.IsNullOrEmpty(payload.JurisdictionLevel) || payload.ZoneLevel != WfZoneLevel.State)
            {
                var instance = await _db.utblWfInstances.AsNoTracking().FirstOrDefaultAsync(i => i.Id == payload.Id, cancellationToken);
                if (instance == null)
                    return new List<WorkflowUser>();
                zone = await _directory.Jurisdictions.InstanceZoneAsync(instance, cancellationToken);
            }
            var users = await _directory.FindEligibleUsersAsync(rule, zone, cancellationToken);
            return users.Take(Math.Max(1, _options.MaxPoolRecipients)).ToList();
        }

        /// <summary>A message to named users (e.g. a transfer awaiting their approval).</summary>
        private async Task<WorkflowNotification?> ForMessageAsync(WorkflowOutboxEvent workflowEvent, CancellationToken cancellationToken)
        {
            var payload = WorkflowJson.Deserialize<MessageEventPayload>(workflowEvent.PayloadJson);
            if (payload == null)
                return null;

            var notification = await NewAsync(payload.InstanceId, payload.SubjectId, payload.SubjectNumber, cancellationToken);
            notification.Title = payload.Title;
            notification.Message = payload.Message;
            notification.ToApplicant = payload.ToApplicant;
            notification.Recipients = await UsersAsync(payload.UserIds, cancellationToken);
            return notification;
        }

        // ------------------------------------------------------------------ helpers

        private async Task<WorkflowNotification> NewAsync(Guid? instanceId, string? subjectId, string? subjectNumber, CancellationToken cancellationToken)
        {
            var instance = instanceId == null ? null : await _db.utblWfInstances.AsNoTracking()
                .Where(i => i.Id == instanceId)
                .Select(i => new { i.SubjectId, i.SubjectNumber, ServiceName = i.Service.Name })
                .FirstOrDefaultAsync(cancellationToken);

            return new WorkflowNotification
            {
                InstanceId = instanceId,
                SubjectId = subjectId ?? instance?.SubjectId,
                SubjectNumber = subjectNumber ?? instance?.SubjectNumber,
                ServiceName = instance?.ServiceName
            };
        }

        /// <summary>The officer holding the task, otherwise everyone eligible for the pool (capped).</summary>
        private async Task<List<WorkflowUser>> OfficersAsync(string? holderId, TaskEventPayload payload, CancellationToken cancellationToken)
        {
            if (!string.IsNullOrEmpty(holderId))
                return await UsersAsync(new[] { holderId }, cancellationToken);

            var rule = new AssignmentRule
            {
                Roles = payload.Roles,
                PermissionKey = string.IsNullOrWhiteSpace(payload.Permission) ? null : payload.Permission,
                ZoneLevel = payload.ZoneLevel,
                JurisdictionLevelId = payload.JurisdictionLevelId,
                OrgUnitIds = payload.OrgUnitIds,
                DesignationIds = payload.DesignationIds
            };
            var zone = new ZoneRef
            {
                DistrictID = payload.DistrictID, BlockID = payload.BlockID, GPUID = payload.GPUID,
                Values = payload.JurisdictionLevelId is > 0 && payload.JurisdictionValueId != null
                    ? new Dictionary<int, long> { [payload.JurisdictionLevelId.Value] = payload.JurisdictionValueId.Value }
                    : new Dictionary<int, long>()
            };
            var users = await _directory.FindEligibleUsersAsync(rule, zone, cancellationToken);
            return users.Take(Math.Max(1, _options.MaxPoolRecipients)).ToList();
        }

        private async Task<List<WorkflowUser>> UsersAsync(IEnumerable<string?> userIds, CancellationToken cancellationToken)
        {
            var users = new List<WorkflowUser>();
            foreach (var id in userIds.Where(id => !string.IsNullOrEmpty(id)).Distinct())
            {
                var user = await _people.GetAsync(id, cancellationToken);
                if (user != null)
                    users.Add(user);
            }
            return users;
        }

        private static string Number(string? subjectNumber) => string.IsNullOrEmpty(subjectNumber) ? "(no number)" : subjectNumber;

        private static string RemarksLine(string? remarks) =>
            string.IsNullOrWhiteSpace(remarks) ? string.Empty : $" Remarks: {remarks.Trim()}";
    }
}
