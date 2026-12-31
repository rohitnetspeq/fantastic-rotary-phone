using ATOGRegistration.Workflow.Models.Constants;
using ATOGRegistration.Workflow.Models.Dtos.Graph;
using ATOGRegistration.Workflow.Models.Enums;
using System.ComponentModel.DataAnnotations;
using System.Text.Json.Serialization;

namespace ATOGRegistration.Workflow.Models.Dtos.Runtime
{
    /// <summary>The user performing an operation, supplied by the API layer.</summary>
    public class WorkflowActor
    {
        public string? UserId { get; set; }
        public string? DisplayName { get; set; }
        public string? IPAddress { get; set; }

        public static WorkflowActor System { get; } = new() { DisplayName = "System" };
    }

    /// <summary>A document attached to an action: where the host stored it (e.g. /uploads/documents/….pdf) and its name.</summary>
    public class ActionDocumentRef
    {
        [Required, StringLength(500)]
        public string Path { get; set; } = string.Empty;

        [StringLength(255)]
        public string? FileName { get; set; }
    }

    /// <summary>Extra data of a history entry (utblWfAuditLog.DataJson).</summary>
    public class AuditDataDto
    {
        public ActionDocumentRef? Document { get; set; }

        /// <summary>The step's form (e.g. inspection report) filled with the action, if any.</summary>
        public StageFormEntry? StageForm { get; set; }

        /// <summary>Answers changed when the application form was saved (an "Edited" entry).</summary>
        public List<FieldChange>? Changes { get; set; }
    }

    /// <summary>One answer of the application form changed on a save: before and after, as short text.</summary>
    public class FieldChange
    {
        public string Field { get; set; } = string.Empty;
        public string? Title { get; set; }
        public string? Old { get; set; }
        public string? New { get; set; }
    }

    /// <summary>The application form was saved with these changes (by the applicant or an officer).</summary>
    public class RecordChangesRequest
    {
        public string SubjectId { get; set; } = string.Empty;
        public List<FieldChange> Changes { get; set; } = new();
    }

    /// <summary>
    /// Answers of a step's form (ReviewParams.StageFormId) saved with an action. Files are stored by the host first;
    /// the answers keep their addresses.
    /// </summary>
    public class StageFormEntry
    {
        public string FormId { get; set; } = string.Empty;
        public string? Title { get; set; }

        /// <summary>The published version of the form it was filled with (null: never published); it reopens with it.</summary>
        public int? FormVersion { get; set; }

        /// <summary>The answers as a JSON object (SurveyJS data), keyed by question name (the form's field ids).</summary>
        public string DataJson { get; set; } = "{}";
    }

    public class ExecuteActionRequest
    {
        [Required]
        public Guid TaskId { get; set; }

        [Required, StringLength(100)]
        public string ActionKey { get; set; } = string.Empty;

        [StringLength(2000)]
        public string? Remarks { get; set; }

        /// <summary>The one-time code sent for this action, when the button asks for one (ActionDefinition.Otp).</summary>
        [StringLength(20)]
        public string? Otp { get; set; }

        /// <summary>Optional: a document attached with the action (stored by the host; see <see cref="ActionDocumentRef"/>).</summary>
        public ActionDocumentRef? Document { get; set; }

        /// <summary>For chooseStep actions.</summary>
        public string? TargetNodeId { get; set; }

        /// <summary>For consult and transfer actions.</summary>
        public string? TargetUserId { get; set; }

        /// <summary>For buttons that let the officer pick who acts next (ActionDefinition.PickNextOfficer).</summary>
        public string? NextOfficerId { get; set; }

        /// <summary>For buttons that book an officer's time (ActionDefinition.Appointment): the day, or the day and start time.</summary>
        public DateTime? AppointmentOn { get; set; }

        /// <summary>For applicant returns with field picking.</summary>
        public List<string>? ReturnedFields { get; set; }

        /// <summary>Unique per click; a repeated key is treated as already processed.</summary>
        public string? IdempotencyKey { get; set; }

        /// <summary>For "Change jurisdiction": the new district / block / GPU, or the new location.</summary>
        public JurisdictionChangeRequest? Jurisdiction { get; set; }

        /// <summary>
        /// Answers of the step's form as a JSON object, for actions that ask for it (ActionDefinition.StageFormMode).
        /// Files must already be stored by the host (no base64 data).
        /// </summary>
        public string? StageFormData { get; set; }

        /// <summary>
        /// Set by your own API endpoint (never bound from a request body): actions whose <c>custom.apiUrl</c> is set
        /// are refused unless they come through code that sets this.
        /// </summary>
        [JsonIgnore]
        public bool FromOwnEndpoint { get; set; }
    }

    public class ActionOutcomeDto
    {
        public Guid InstanceId { get; set; }
        public WfStatus Status { get; set; }
        public string? CurrentNodeId { get; set; }
        public string? CurrentNodeName { get; set; }
        public bool IsApproved { get; set; }
        public bool AlreadyProcessed { get; set; }
    }

    public enum InboxView
    {
        /// <summary>Tasks assigned to or claimed by me.</summary>
        Mine = 0,
        /// <summary>Unassigned tasks I am eligible to claim.</summary>
        Pool = 1,
        /// <summary>Applications marked to me for remarks.</summary>
        Consults = 2,
        /// <summary>Mine + pool past their due date.</summary>
        Overdue = 3,
        /// <summary>Tasks I completed.</summary>
        ActionedByMe = 4
    }

    public class InboxQuery
    {
        public InboxView View { get; set; } = InboxView.Mine;
        public string? ServiceCode { get; set; }
        public string? Search { get; set; }
        public long? DistrictID { get; set; }
        public long? BlockID { get; set; }
        public int PageNumber { get; set; } = 1;
        public int PageSize { get; set; } = 20;
    }

    public class InboxItemDto
    {
        public Guid TaskId { get; set; }
        public Guid InstanceId { get; set; }
        public string ServiceCode { get; set; } = string.Empty;
        public string ServiceName { get; set; } = string.Empty;
        public string SubjectId { get; set; } = string.Empty;
        public string? SubjectNumber { get; set; }
        public string NodeId { get; set; } = string.Empty;
        public string? NodeName { get; set; }
        public WfTaskType TaskType { get; set; }
        public WfTaskStatus TaskStatus { get; set; }
        public WfStatus Status { get; set; }
        public string? AssignedToId { get; set; }
        public string? ClaimedById { get; set; }
        public DateTime CreatedOn { get; set; }
        public DateTime? DueOn { get; set; }
        public bool IsOverdue { get; set; }
        public DateTime? CompletedOn { get; set; }
        public string? ActionKey { get; set; }

        /// <summary>Waiting Period: when it ends (UTC); null while its start date is still empty.</summary>
        public DateTime? ElapsesOn { get; set; }
        public bool IsTimer { get; set; }
    }

    /// <summary>A button's one-time code, as the dialog needs it (ActionDefinition.Otp).</summary>
    public class ActionOtpDto
    {
        public string? Channel { get; set; }
        public int Length { get; set; }
        public string Characters { get; set; } = string.Empty;
        public int ValidMinutes { get; set; }
        public int ResendSeconds { get; set; }
    }

    public class RequestActionOtpRequest
    {
        public Guid TaskId { get; set; }
        public string ActionKey { get; set; } = string.Empty;
    }

    /// <summary>A code was sent: where to, until when, and when another may be asked for.</summary>
    public class OtpChallengeDto
    {
        public Guid ChallengeId { get; set; }
        public string? SentTo { get; set; }
        public DateTime ExpiresOn { get; set; }
        public DateTime ResendAfter { get; set; }
        public int Length { get; set; }
        public string Characters { get; set; } = string.Empty;
    }

    /// <summary>The documents a step checks, with this step's checks and earlier steps' for reference.</summary>
    public class DocumentChecksDto
    {
        public bool CanCheck { get; set; }

        /// <summary>
        /// What the officer should know: pull the application before checking, or that the documents marked for
        /// re-upload reach the applicant only with a return button (named). Null when there is nothing to say.
        /// </summary>
        public string? Notice { get; set; }

        public bool ProblemRemarksRequired { get; set; }
        public List<DocumentCheckStatus> Statuses { get; set; } = new();
        public List<DocumentCheckItemDto> Documents { get; set; } = new();
    }

    public class DocumentCheckItemDto
    {
        public string Field { get; set; } = string.Empty;
        public string Title { get; set; } = string.Empty;

        /// <summary>The answer as saved (the upload: names and file addresses), for a link to open it.</summary>
        public string? ValueJson { get; set; }

        /// <summary>This step's latest check (null: not checked, or the file changed since: <see cref="Changed"/>).</summary>
        public string? Status { get; set; }
        public string? StatusLabel { get; set; }
        public bool Ok { get; set; }
        public string? Remarks { get; set; }
        public string? CheckedBy { get; set; }
        public DateTime? CheckedOn { get; set; }

        /// <summary>Checked before, but the applicant replaced the file since: to check again.</summary>
        public bool Changed { get; set; }

        /// <summary>Other steps' latest checks of the same file.</summary>
        public List<DocumentCheckNoteDto> OtherSteps { get; set; } = new();
    }

    public class DocumentCheckNoteDto
    {
        public string StepName { get; set; } = string.Empty;
        public string? StatusLabel { get; set; }
        public bool Ok { get; set; }
        public string? Remarks { get; set; }
        public string? CheckedBy { get; set; }
        public DateTime CheckedOn { get; set; }
    }

    public class RecordDocumentCheckRequest
    {
        public Guid TaskId { get; set; }

        [StringLength(200)]
        public string Field { get; set; } = string.Empty;

        /// <summary>A status key of the step; empty: take the check back.</summary>
        [StringLength(50)]
        public string? Status { get; set; }

        [StringLength(1000)]
        public string? Remarks { get; set; }
    }

    public class AvailableActionDto
    {
        /// <summary>Offered but disabled: why (documents not verified, EnabledWhen not met). Null: it can be taken.</summary>
        public string? BlockedReason { get; set; }

        /// <summary>Remarks, when given, need at least this many characters.</summary>
        public int? RemarksMinLength { get; set; }

        /// <summary>The user confirms with a one-time code (null: none).</summary>
        public ActionOtpDto? Otp { get; set; }

        public string Key { get; set; } = string.Empty;
        public string Kind { get; set; } = string.Empty;
        public string Label { get; set; } = string.Empty;
        public string? Style { get; set; }
        public bool RemarksRequired { get; set; }
        public bool PickFields { get; set; }

        /// <summary>With PickFields: the fields offered (empty = every field of the form).</summary>
        public List<string> PickableFields { get; set; } = new();

        /// <summary>hidden | optional | required: the report form (its own, or the step's StageFormId) saved with this action.</summary>
        public string StageFormMode { get; set; } = FieldModes.Hidden;

        /// <summary>The action's own report form, filled in its dialog (null: the step's form on the page, if any).</summary>
        public string? FormId { get; set; }
        public string? FormTitle { get; set; }

        public bool FinalApproval { get; set; }
        public string? ConfirmMessage { get; set; }

        /// <summary>For chooseStep: steps the officer may pick.</summary>
        public List<StepOptionDto> TargetSteps { get; set; } = new();

        /// <summary>For consult: roles the target user must hold.</summary>
        public List<string> AllowedRoles { get; set; } = new();

        /// <summary>For openPage: the host page to open (tokens {subjectId}, {formId}, {actionKey} are filled in by the client).</summary>
        public string? PageUrl { get; set; }

        /// <summary>Your own dialog form, Web submit and/or API endpoint for the action, if any.</summary>
        public CustomHandling? Custom { get; set; }

        /// <summary>hidden | optional | required (<see cref="RemarksRequired"/> is true for required).</summary>
        public string RemarksMode { get; set; } = FieldModes.Optional;

        /// <summary>hidden | optional | required: a document the user attaches with the action.</summary>
        public string DocumentMode { get; set; } = FieldModes.Hidden;
        public string? DocumentLabel { get; set; }

        /// <summary>A report form whose latest saved copy is offered for download above the upload box (to sign and upload back).</summary>
        public string? DocumentReportFormId { get; set; }

        /// <summary>Two-step button: the button its dialog goes on to once its form is saved (not offered on its own).</summary>
        public string? ThenAction { get; set; }

        /// <summary>This button is the second step of that button (not shown on its own).</summary>
        public string? SecondStepOf { get; set; }

        /// <summary>The button's own form has been saved on this application (a two-step button opens at its second step).</summary>
        public bool OwnFormSaved { get; set; }

        /// <summary>For "Change jurisdiction": the levels it may change (top first), with the current values.</summary>
        public List<TransferLevelDto> TransferLevels { get; set; } = new();

        /// <summary>For "Change jurisdiction": none | role | user | chosen (the officer picks the approver).</summary>
        public string? ApprovalMode { get; set; }

        /// <summary>
        /// The officer picks who acts next: optional | required (null: no). The officers come from
        /// IWorkflowQueryService.GetNextOfficerCandidatesAsync (for send to step: of the chosen step).
        /// </summary>
        public string? PickNextOfficer { get; set; }

        /// <summary>With PickNextOfficer on a wired button: the step the officer is picked for.</summary>
        public string? NextStepName { get; set; }

        /// <summary>The action's own form starts from these answers (ActionDefinition.PrefillForm): the latest saved for it.</summary>
        public string? FormDataJson { get; set; }

        /// <summary>Questions of the action's own form filled with a suggested value (FormDataJson has them).</summary>
        public List<string> SuggestedFields { get; set; } = new();

        /// <summary>The button books an officer's time (null: it does not).</summary>
        public AppointmentSettingsDto? Appointment { get; set; }

        /// <summary>For after-end edit actions: the questions that may change.</summary>
        public List<string> EditableFields { get; set; } = new();

        /// <summary>For after-end edit actions: the issued licence and documents print the changed answers too.</summary>
        public bool RefreshDocuments { get; set; }
    }

    /// <summary>What the dialog asks for a button that books an officer's time.</summary>
    public class AppointmentSettingsDto
    {
        public string Label { get; set; } = string.Empty;

        /// <summary>date | dateTime</summary>
        public string Mode { get; set; } = AppointmentModes.Date;
        public bool Required { get; set; }

        /// <summary>The first and last day that may be chosen (yyyy-MM-dd).</summary>
        public string MinDate { get; set; } = string.Empty;
        public string? MaxDate { get; set; }
        public bool SkipWeekends { get; set; }
        public int DurationMinutes { get; set; }

        /// <summary>Whose time it books: actor | nextOfficer.</summary>
        public string Officer { get; set; } = AppointmentOfficers.Actor;
    }

    /// <summary>A booking of an officer's time (utblWfAppointments).</summary>
    public class AppointmentDto
    {
        public long Id { get; set; }
        public string SubjectId { get; set; } = string.Empty;
        public string? SubjectNumber { get; set; }
        public string Title { get; set; } = string.Empty;
        public string? StepName { get; set; }
        public string OfficerId { get; set; } = string.Empty;
        public string? OfficerName { get; set; }
        public DateTime StartsOn { get; set; }
        public DateTime EndsOn { get; set; }
        public bool WholeDay { get; set; }
        public string? BookedByName { get; set; }
        public DateTime BookedOn { get; set; }
        public DateTime? CancelledOn { get; set; }
        public string? CancelReason { get; set; }
    }

    public class AppointmentQuery
    {
        /// <summary>Whose bookings (null: any officer; the API passes the signed-in user).</summary>
        public string? OfficerId { get; set; }
        public string? SubjectId { get; set; }
        public DateTime? From { get; set; }
        public DateTime? To { get; set; }
        public bool IncludeCancelled { get; set; }
    }

    /// <summary>Where a user may verify an application's bank receipt for a fee now (see IWorkflowQueryService).</summary>
    public class OfflineReceiptAccessDto
    {
        /// <summary>none | desk (accept / return it at Bank Receipts) | step (with the buttons of the step they act on).</summary>
        public string Mode { get; set; } = OfflineReceiptAccessModes.None;

        /// <summary>The step the application waits at.</summary>
        public string? StepName { get; set; }
    }

    public static class OfflineReceiptAccessModes
    {
        public const string None = "none";
        public const string Desk = "desk";
        public const string Step = "step";
    }

    public class StepOptionDto
    {
        public string NodeId { get; set; } = string.Empty;
        public string Name { get; set; } = string.Empty;
    }

    public class TaskDetailDto
    {
        public InboxItemDto Task { get; set; } = new();
        public string? StageFormId { get; set; }
        public string? StageFormTitle { get; set; }

        /// <summary>The answers last saved for the step's form on this application (prefills it), if any.</summary>
        public string? StageFormDataJson { get; set; }

        /// <summary>Questions of the step's form filled with a suggested value (StageFormDataJson has them).</summary>
        public List<string> StageFormSuggestedFields { get; set; } = new();

        /// <summary>Roles that fill the step's report form (empty = any officer of the step; null = not a report form).</summary>
        public IReadOnlyList<string>? StageFormRoles { get; set; }

        /// <summary>The user is mapped to fill the step's report form.</summary>
        public bool CanFillStageForm { get; set; }

        public string FormAccess { get; set; } = "readOnly";
        public List<string> EditableFields { get; set; } = new();

        /// <summary>
        /// The applicant's return or hold lets them change nothing but the fee (e.g. upload another bank receipt): the
        /// form is read-only and resubmitting needs the fee paid or a new receipt.
        /// </summary>
        public bool PaymentOnly { get; set; }
        public string? Instructions { get; set; }

        /// <summary>For Wait for Event steps: the awaited event key (e.g. "payment").</summary>
        public string? WaitingForEvent { get; set; }

        /// <summary>For Applicant Action steps: correction | upload | acknowledge (acknowledge does not open the form).</summary>
        public string? ApplicantKind { get; set; }

        /// <summary>For generation steps: what is being generated (e.g. "Trade Licence").</summary>
        public string? DocumentLabel { get; set; }

        /// <summary>For generation steps: your own code for "Mark generated", if any.</summary>
        public CustomHandling? GenerateCustom { get; set; }

        /// <summary>The latest remarks that led to this task (e.g. why it was returned, or the consult question).</summary>
        public string? LastRemarks { get; set; }
        public string? LastRemarksBy { get; set; }
        public string? LastRemarksAction { get; set; }

        public bool CanAct { get; set; }
        public List<AvailableActionDto> Actions { get; set; } = new();

        /// <summary>The step checks each uploaded document (ReviewParams.DocumentChecks); null: it does not.</summary>
        public DocumentChecksDto? DocumentChecks { get; set; }

        /// <summary>The step verifies bank receipts of fees paid offline (ReviewParams), limited to a fee when set.</summary>
        public bool VerifiesOfflinePayments { get; set; }
        public string? OfflinePaymentPurpose { get; set; }

        /// <summary>The officer of the step assesses a fee (ReviewParams.FeeAssessment); null: no assessment.</summary>
        public FeeAssessmentSettings? FeeAssessment { get; set; }
    }

    public class InstanceSummaryDto
    {
        public Guid InstanceId { get; set; }
        public string ServiceCode { get; set; } = string.Empty;
        public string ServiceName { get; set; } = string.Empty;
        public Guid DefinitionId { get; set; }
        public string DefinitionCode { get; set; } = string.Empty;
        public int DefinitionVersion { get; set; }
        public string SubjectId { get; set; } = string.Empty;
        public string? SubjectNumber { get; set; }
        public string ApplicantUserId { get; set; } = string.Empty;
        public WfStatus Status { get; set; }

        /// <summary>Status shown to users (custom when the step set one).</summary>
        public string StatusName { get; set; } = string.Empty;
        public string StatusColor { get; set; } = "secondary";
        public string CurrentNodeId { get; set; } = string.Empty;
        public string? CurrentNodeName { get; set; }
        public bool IsApproved { get; set; }
        public DateTime? ApprovedOn { get; set; }

        /// <summary>Who approved it finally (for the host, not sent by the API); the applicant when their payment completed it.</summary>
        [System.Text.Json.Serialization.JsonIgnore]
        public string? ApprovedById { get; set; }
        public DateTime StartedOn { get; set; }
        public DateTime? CompletedOn { get; set; }
        public List<InboxItemDto> OpenTasks { get; set; } = new();
        public List<string> VisitedNodeIds { get; set; } = new();
    }

    public class TimelineEntryDto
    {
        public long Id { get; set; }
        public string EventType { get; set; } = string.Empty;
        public string? FromNodeId { get; set; }
        public string? ToNodeId { get; set; }
        public string? ActionKey { get; set; }
        public string? ActionLabel { get; set; }
        public WfStatus? StatusAfter { get; set; }
        public string? ActorId { get; set; }
        public string? ActorName { get; set; }
        public WfActorType ActorType { get; set; }
        public string? Remarks { get; set; }
        public DateTime PerformedOn { get; set; }

        /// <summary>Document attached with the action, if any.</summary>
        public ActionDocumentRef? Document { get; set; }

        /// <summary>The step's form filled with the action, if any.</summary>
        public StageFormEntry? StageForm { get; set; }

        /// <summary>"Edited" entries: the answers changed.</summary>
        public List<FieldChange>? Changes { get; set; }
    }

    public class StartWorkflowRequest
    {
        public string ServiceCode { get; set; } = string.Empty;
        public string SubjectId { get; set; } = string.Empty;
    }

    /// <summary>Something outside the workflow happened to an application (payment received, report uploaded…).</summary>
    public class EventSignalRequest
    {
        public string SubjectId { get; set; } = string.Empty;

        /// <summary>The event key a Wait for Event step listens for, e.g. "payment".</summary>
        public string EventKey { get; set; } = string.Empty;

        /// <summary>Payment reference, report number…</summary>
        public string? Reference { get; set; }
        public string? Remarks { get; set; }
    }

    public class SubjectSignalRequest
    {
        public string SubjectId { get; set; } = string.Empty;

        /// <summary>Payment reference or generated document number.</summary>
        public string? Reference { get; set; }
        public string? Remarks { get; set; }

        /// <summary>
        /// Set by your own API endpoint (never bound from a request body): actions whose <c>custom.apiUrl</c> is set
        /// are refused unless they come through code that sets this.
        /// </summary>
        [JsonIgnore]
        public bool FromOwnEndpoint { get; set; }
    }

    /// <summary>Takes back an application that is with the applicant (undo a return or hold).</summary>
    public class RecallRequest
    {
        public string SubjectId { get; set; } = string.Empty;
        public string? Remarks { get; set; }
    }

    /// <summary>The new jurisdiction of a "Change jurisdiction" (transfer) action.</summary>
    public class JurisdictionChangeRequest
    {
        /// <summary>
        /// The new values by level code (e.g. "range" → "12"), as the form's choices give them (a value's external id,
        /// else its id).
        /// </summary>
        public Dictionary<string, string> Values { get; set; } = new();

        /// <summary>When the approver is picked by the officer: who approves the transfer.</summary>
        public string? ApproverUserId { get; set; }
    }

    /// <summary>A level a transfer may change, with the application's value of it now (for the dialog's choices).</summary>
    public class TransferLevelDto
    {
        public string Code { get; set; } = string.Empty;
        public string Name { get; set; } = string.Empty;

        /// <summary>
        /// The level its choices depend on: the nearest level above it the dialog offers too, else the level right above
        /// it; null for a top level.
        /// </summary>
        public string? ParentCode { get; set; }

        /// <summary>The application's value of <see cref="ParentCode"/> now (its choices when that level is not offered here).</summary>
        public string? ParentCurrentValue { get; set; }
        public string? CurrentValue { get; set; }
        public string? CurrentName { get; set; }
    }

    /// <summary>A transfer waiting for approval (or decided).</summary>
    public class TransferRequestDto
    {
        public Guid Id { get; set; }
        public string SubjectId { get; set; } = string.Empty;
        public string? SubjectNumber { get; set; }
        public string ActionLabel { get; set; } = string.Empty;
        public string RequestedById { get; set; } = string.Empty;
        public string RequestedByName { get; set; } = string.Empty;
        public DateTime RequestedOn { get; set; }
        public string? Remarks { get; set; }

        /// <summary>Old → new per level, by name.</summary>
        public List<FieldChange> Changes { get; set; } = new();
        public string Status { get; set; } = string.Empty;
        public string? ApproverName { get; set; }

        /// <summary>The user asking may approve or reject it.</summary>
        public bool CanDecide { get; set; }
    }

    public class DecideTransferRequest
    {
        public Guid RequestId { get; set; }
        public bool Approve { get; set; }

        [StringLength(2000)]
        public string? Remarks { get; set; }
    }

    /// <summary>One of the signed-in user's buttons on an application, by the application's id (api/workflow/tasks/subject/{id}/action).</summary>
    public class SubjectActionRequest
    {
        [Required, StringLength(100)]
        public string ActionKey { get; set; } = string.Empty;

        [StringLength(2000)]
        public string? Remarks { get; set; }
        public string? TargetNodeId { get; set; }
        public string? TargetUserId { get; set; }
        public string? NextOfficerId { get; set; }
        public string? StageFormData { get; set; }
        public ActionDocumentRef? Document { get; set; }
        public string? IdempotencyKey { get; set; }
    }

    /// <summary>Takes an application from the officer of a lower step to the supervisor's own step (ReviewParams.TakeBack).</summary>
    public class TakeBackRequest
    {
        [Required, StringLength(100)]
        public string SubjectId { get; set; } = string.Empty;

        [StringLength(2000)]
        public string? Remarks { get; set; }
    }

    /// <summary>Hands an application waiting at an officer step to another officer (ReviewParams.Reassign).</summary>
    public class ReassignRequest
    {
        [Required, StringLength(100)]
        public string SubjectId { get; set; } = string.Empty;

        [Required, StringLength(450)]
        public string TargetUserId { get; set; } = string.Empty;

        [StringLength(2000)]
        public string? Remarks { get; set; }
    }

    /// <summary>Hands an application to another applicant (IWorkflowEngine.ChangeApplicantAsync).</summary>
    public class ChangeApplicantRequest
    {
        [Required, StringLength(100)]
        public string SubjectId { get; set; } = string.Empty;

        [Required, StringLength(450)]
        public string NewApplicantUserId { get; set; } = string.Empty;

        [StringLength(2000)]
        public string? Remarks { get; set; }
    }

    /// <summary>An after-end action (reject/cancel) on a finished application.</summary>
    public class EndActionRequest
    {
        [Required, StringLength(100)]
        public string SubjectId { get; set; } = string.Empty;

        [Required, StringLength(100)]
        public string ActionKey { get; set; } = string.Empty;

        [StringLength(2000)]
        public string? Remarks { get; set; }

        /// <summary>Optional: a document attached with the action (stored by the host; see <see cref="ActionDocumentRef"/>).</summary>
        public ActionDocumentRef? Document { get; set; }

        /// <summary>
        /// Set by your own API endpoint (never bound from a request body): actions whose <c>custom.apiUrl</c> is set
        /// are refused unless they come through code that sets this.
        /// </summary>
        [JsonIgnore]
        public bool FromOwnEndpoint { get; set; }
    }

    public class AdminMoveRequest
    {
        public string SubjectId { get; set; } = string.Empty;
        public string NodeId { get; set; } = string.Empty;
        public string Reason { get; set; } = string.Empty;
    }

    /// <summary>Workflow state of one record for list screens, and the current user's open task on it (if any).</summary>
    public class SubjectWorkflowSummaryDto
    {
        public string SubjectId { get; set; } = string.Empty;
        public Guid InstanceId { get; set; }

        /// <summary>The service (application type) the record runs under.</summary>
        public string ServiceCode { get; set; } = string.Empty;

        public WfStatus Status { get; set; }

        /// <summary>Status shown to users: the utblWfStatuses entry (custom when the step set one).</summary>
        public int StatusId { get; set; }
        public string StatusName { get; set; } = string.Empty;
        public string StatusColor { get; set; } = "secondary";
        public string? CurrentNodeName { get; set; }
        public bool IsApproved { get; set; }
        public bool IsFinished { get; set; }

        /// <summary>The user's task on the record: assigned to them, or waiting in a pool they belong to.</summary>
        public Guid? MyTaskId { get; set; }
        public WfTaskType? MyTaskType { get; set; }
        public bool IsOverdue { get; set; }

        /// <summary>For the user's Wait for Event task: the awaited event key (e.g. "payment"), so the list can offer "Pay".</summary>
        public string? WaitingForEvent { get; set; }

        public bool NeedsMyAction => MyTaskId != null;
    }
}
