using ATOGRegistration.Workflow.Models.Dtos.Adapters;
using ATOGRegistration.Workflow.Models.Enums;

namespace ATOGRegistration.Workflow.Models.Dtos.Notifications
{
    /// <summary>A queued workflow event (outbox row) handed to event handlers.</summary>
    public class WorkflowOutboxEvent
    {
        public long Id { get; set; }
        public Guid? InstanceId { get; set; }
        public string EventType { get; set; } = string.Empty;
        public string PayloadJson { get; set; } = string.Empty;
        public int Attempts { get; set; }
        public DateTime CreatedOn { get; set; }
    }

    /// <summary>A message for people, built by the engine from a workflow event. The host decides how to deliver it.</summary>
    public class WorkflowNotification
    {
        /// <summary>Outbox row id; stable across retries, so hosts can de-duplicate.</summary>
        public long EventId { get; set; }
        public string EventType { get; set; } = string.Empty;

        public Guid? InstanceId { get; set; }
        public Guid? TaskId { get; set; }
        public string? SubjectId { get; set; }
        public string? SubjectNumber { get; set; }
        public string? ServiceName { get; set; }
        public string? StepName { get; set; }

        public string Title { get; set; } = string.Empty;
        public string Message { get; set; } = string.Empty;

        /// <summary>True when the recipient is the applicant (link to their application rather than the officer inbox).</summary>
        public bool ToApplicant { get; set; }

        public List<WorkflowUser> Recipients { get; set; } = new();

        /// <summary>How it is sent (NotifyChannels: email, sms, app); empty: every channel the host has switched on.</summary>
        public List<string> Channels { get; set; } = new();

        /// <summary>
        /// A Notify step's own SMS (its DLT text, filled in, except {name} and {link}) and template id. Null: the host's
        /// SMS text for this kind of notification.
        /// </summary>
        public string? SmsText { get; set; }
        public string? SmsTemplateId { get; set; }

        /// <summary>
        /// Addresses told by email and SMS only, with no account behind them: the applicant's contact from the form when
        /// the account's is used too (NotifyApplicantContact.Both) or no account filed it.
        /// </summary>
        public List<NotifyContact> Contacts { get; set; } = new();
    }

    /// <summary>An email address and/or mobile number to tell, with the name used for {name}.</summary>
    public class NotifyContact
    {
        public string? Name { get; set; }
        public string? Email { get; set; }
        public string? Phone { get; set; }
    }

    /// <summary>Payload of task events (created, overdue).</summary>
    public class TaskEventPayload
    {
        public Guid TaskId { get; set; }
        public Guid InstanceId { get; set; }
        public string? SubjectId { get; set; }
        public string? SubjectNumber { get; set; }
        public string? NodeName { get; set; }
        public WfTaskType TaskType { get; set; }
        public string? AssignedToId { get; set; }
        public string? ClaimedById { get; set; }
        public List<string> Roles { get; set; } = new();
        public string? Permission { get; set; }
        public WfZoneLevel ZoneLevel { get; set; }
        public long? DistrictID { get; set; }
        public long? BlockID { get; set; }
        public long? GPUID { get; set; }

        /// <summary>The step's jurisdiction level and the application's value of it (pool recipients).</summary>
        public int? JurisdictionLevelId { get; set; }
        public long? JurisdictionValueId { get; set; }
        public List<int> OrgUnitIds { get; set; } = new();
        public List<int> DesignationIds { get; set; } = new();
        public DateTime? DueOn { get; set; }
        public string? Remarks { get; set; }
        public int ReminderCount { get; set; }
    }

    /// <summary>Payload of the Notify step.</summary>
    /// <summary>Payload of workflow.message: a message to named users.</summary>
    public class MessageEventPayload
    {
        public Guid InstanceId { get; set; }
        public string? SubjectId { get; set; }
        public string? SubjectNumber { get; set; }
        public List<string> UserIds { get; set; } = new();
        public bool ToApplicant { get; set; }
        public string Title { get; set; } = string.Empty;
        public string Message { get; set; } = string.Empty;
    }

    public class NotifyEventPayload
    {
        public Guid Id { get; set; }
        public string? SubjectId { get; set; }
        public string? SubjectNumber { get; set; }
        public string? ApplicantUserId { get; set; }
        public string Recipients { get; set; } = "applicant";

        /// <summary>Who is told (NotifyRecipients); empty in events queued before it existed: <see cref="Recipients"/>.</summary>
        public List<string> To { get; set; } = new();
        public List<string> Roles { get; set; } = new();
        public string? Permission { get; set; }
        public string? JurisdictionLevel { get; set; }
        public WfZoneLevel ZoneLevel { get; set; } = WfZoneLevel.State;
        public string? StepNodeId { get; set; }
        public string? UserId { get; set; }

        /// <summary>The person who took the action that led to the Notify step (null: the system).</summary>
        public string? ActorId { get; set; }
        public string? ActorName { get; set; }

        /// <summary>The button that led to the Notify step and its remarks ({action}, {remarks}).</summary>
        public string? ActionLabel { get; set; }
        public string? Remarks { get; set; }

        /// <summary>For previousOfficer (workflow notifications on events): the officer who had the application before.</summary>
        public string? PreviousOfficerId { get; set; }
        public string? Subject { get; set; }
        public string Message { get; set; } = string.Empty;

        public List<string> Channels { get; set; } = new();
        public string? SmsText { get; set; }
        public string? SmsTemplateId { get; set; }

        /// <summary>
        /// The applicant's mobile, email and name as answered in the form when the step ran (NotifyParams.Applicant*Field),
        /// and how they are used (NotifyApplicantContact). FromForm: the step names at least one such question.
        /// </summary>
        public bool ApplicantFromForm { get; set; }
        public string? ApplicantMobile { get; set; }
        public string? ApplicantEmail { get; set; }
        public string? ApplicantName { get; set; }
        public string? ApplicantContact { get; set; }

        /// <summary>The dotted fill-ins read when the step ran ({data.plotNo} ? its answer then).</summary>
        public Dictionary<string, string?> Values { get; set; } = new(StringComparer.OrdinalIgnoreCase);
    }

    /// <summary>
    /// Payload of workflow.actionTaken: a step's button was taken. Handlers match on <see cref="WorkflowCode"/>,
    /// <see cref="NodeId"/> and <see cref="ActionKey"/>. The event can arrive more than once; use the event's Id
    /// (WorkflowOutboxEvent.Id, stable across retries) or <see cref="TaskId"/> to do the work only once.
    /// </summary>
    public class ActionTakenPayload
    {
        public Guid InstanceId { get; set; }
        public Guid TaskId { get; set; }
        public string SubjectId { get; set; } = string.Empty;
        public string? SubjectNumber { get; set; }
        public string WorkflowCode { get; set; } = string.Empty;
        public int WorkflowVersion { get; set; }
        public string NodeId { get; set; } = string.Empty;
        public string? NodeName { get; set; }
        public string ActionKey { get; set; } = string.Empty;
        public string? ActionLabel { get; set; }

        /// <summary>The action's kind (wired, applicant, hold, …; see ActionKinds).</summary>
        public string? ActionKind { get; set; }

        /// <summary>The action leads straight to an End that rejects or cancels the application.</summary>
        public bool Rejects { get; set; }

        /// <summary>The step's "verifies offline payments" setting (ReviewParams), and the fee it is limited to.</summary>
        public bool VerifiesOfflinePayments { get; set; }
        public string? OfflinePaymentPurpose { get; set; }

        /// <summary>
        /// With VerifiesOfflinePayments: what the button does to waiting bank receipts (ReceiptOutcomes). Null in events
        /// written before the setting existed, or when the button leaves it to the default for its kind.
        /// </summary>
        public string? ReceiptOutcome { get; set; }
        public string? ActorId { get; set; }
        public string? ActorName { get; set; }
        public string? Remarks { get; set; }
        public DateTime TakenOn { get; set; }
    }
}
