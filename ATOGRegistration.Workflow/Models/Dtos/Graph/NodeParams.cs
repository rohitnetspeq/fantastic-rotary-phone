using ATOGRegistration.Workflow.Models.Constants;
using ATOGRegistration.Workflow.Models.Enums;
using System.Text.Json;

namespace ATOGRegistration.Workflow.Models.Dtos.Graph
{
    /// <summary>Who works on a step.</summary>
    public class AssignmentParams
    {
        /// <summary>role | permission | user | previousActor | applicant</summary>
        public string By { get; set; } = AssignBy.Role;
        public List<string> Roles { get; set; } = new();
        public string? Permission { get; set; }
        public string? UserId { get; set; }

        /// <summary>For user: the user's name when it was picked (display only; UserId decides).</summary>
        public string? UserName { get; set; }

        /// <summary>For previousActor: the step whose last officer gets this task.</summary>
        public string? NodeId { get; set; }

        public WfZoneLevel ZoneLevel { get; set; } = WfZoneLevel.State;

        /// <summary>
        /// The jurisdiction level (its code, e.g. "range") whose officers work on the step: those mapped to the
        /// application's value of it or to a value above it. Wins over <see cref="ZoneLevel"/> (kept for older workflows).
        /// </summary>
        public string? JurisdictionLevel { get; set; }

        /// <summary>pool (anyone eligible claims) | direct (assigned to one user immediately)</summary>
        public string Strategy { get; set; } = AssignStrategies.Pool;

        /// <summary>For direct: leastLoaded | roundRobin</summary>
        public string Pick { get; set; } = AssignStrategies.LeastLoaded;

        /// <summary>
        /// Department / section the officer must be posted in (Organisation screen), on top of role and jurisdiction:
        /// any | fixed (OrgUnitIds) | applicant (the applicant's unit) | applicantParent (the unit above the applicant's,
        /// e.g. the department of their section). See <see cref="OrgUnitSources"/>.
        /// </summary>
        public string OrgUnitFrom { get; set; } = OrgUnitSources.Any;

        /// <summary>For fixed: the units.</summary>
        public List<int> OrgUnitIds { get; set; } = new();

        /// <summary>Also officers posted in units below the chosen ones (e.g. every section of a department).</summary>
        public bool IncludeSubUnits { get; set; }

        /// <summary>Designations the officer must hold (any of them); empty = any designation.</summary>
        public List<int> DesignationIds { get; set; } = new();
    }

    /// <summary>
    /// Approval of a jurisdiction transfer: none | role (officers with any of <see cref="Roles"/>, covering the
    /// application at <see cref="Level"/> when set) | user (<see cref="UserId"/>) | chosen (the officer requesting picks
    /// the approver, from the officers with the roles when set). See <see cref="TransferApprovalModes"/>.
    /// </summary>
    public class TransferApprovalParams
    {
        public string Mode { get; set; } = TransferApprovalModes.None;
        public List<string> Roles { get; set; } = new();
        public string? UserId { get; set; }

        /// <summary>For user: the user's name when it was picked (display only).</summary>
        public string? UserName { get; set; }

        /// <summary>For role / chosen: the jurisdiction level (code) approvers must cover the application at; null: any.</summary>
        public string? Level { get; set; }
    }

    /// <summary>
    /// Who a transfer action may hand the task to: step (the officers eligible for this step, the default) | role |
    /// permission | user (see <see cref="TransferTargets"/>). Role and permission: officers covering the application at
    /// <see cref="JurisdictionLevel"/> (older workflows: <see cref="ZoneLevel"/>).
    /// </summary>
    public class TransferTargetParams
    {
        public string By { get; set; } = TransferTargets.Step;
        public List<string> Roles { get; set; } = new();
        public string? Permission { get; set; }
        public string? UserId { get; set; }

        /// <summary>For user: the user's name when it was picked (display only; UserId decides).</summary>
        public string? UserName { get; set; }

        public WfZoneLevel ZoneLevel { get; set; } = WfZoneLevel.State;

        /// <summary>The jurisdiction level (code, e.g. "range") the officers must cover the application at; wins over <see cref="ZoneLevel"/>.</summary>
        public string? JurisdictionLevel { get; set; }
    }

    /// <summary>
    /// Who may reassign applications at an officer step: role | permission | user (see <see cref="TransferTargets"/>).
    /// Role and permission: users covering the application at <see cref="JurisdictionLevel"/> (older workflows:
    /// <see cref="ZoneLevel"/>).
    /// </summary>
    public class ReassignParams
    {
        public string By { get; set; } = TransferTargets.Role;
        public List<string> Roles { get; set; } = new();
        public string? Permission { get; set; }
        public string? UserId { get; set; }

        /// <summary>For user: the user's name when it was picked (display only; UserId decides).</summary>
        public string? UserName { get; set; }

        public WfZoneLevel ZoneLevel { get; set; } = WfZoneLevel.State;

        /// <summary>The jurisdiction level (code, e.g. "district") the users must cover the application at; wins over <see cref="ZoneLevel"/>.</summary>
        public string? JurisdictionLevel { get; set; }

        /// <summary>Button text (default "Reassign").</summary>
        public string? Label { get; set; }
    }

    /// <summary>
    /// Who may take an application back from the officer of this step to their own step (ReviewParams.TakeBack), e.g. a
    /// range officer from a beat officer, to return it or give it to someone else from there. Chosen like
    /// <see cref="ReassignParams"/>.
    /// </summary>
    public class TakeBackParams : ReassignParams
    {
        /// <summary>The officer step it comes back to; empty = the officer step that sent it here (forward or back).</summary>
        public string? TargetNodeId { get; set; }
    }

    /// <summary>
    /// "Start from the application's answers" for a question named differently in the report form: the report question
    /// (<see cref="Field"/>) gets the application's answer (<see cref="Source"/>). For lists: with <see cref="Columns"/>,
    /// one report row per application row, each column mapped the same way (cells with the same names are copied too).
    /// </summary>
    public class PrefillMapping
    {
        /// <summary>The report form's question (for a column: the report list's column).</summary>
        public string Field { get; set; } = string.Empty;

        /// <summary>The application's question (for a column: the application list's column); a dotted path reads into a group.</summary>
        public string Source { get; set; } = string.Empty;

        /// <summary>For a list: its columns mapped (empty: the rows are copied as they are).</summary>
        public List<PrefillMapping> Columns { get; set; } = new();
    }

    /// <summary>
    /// A suggested answer of an officer form (a step's report form or a button's own form): worked out by the host from
    /// a formula when the form opens, filled in while the question is empty, and the officer may change it.
    /// </summary>
    public class FieldSuggestion
    {
        /// <summary>The question of the officer form.</summary>
        public string Field { get; set; } = string.Empty;

        /// <summary>
        /// The host's formula (the fee formula language): data.*, reports.*, licence.*, renewal.*, e.g.
        /// <c>renewal.afterGrace ? 2000 + (renewal.daysLate - renewal.graceDays) * 10 : 2000</c>.
        /// </summary>
        public string Formula { get; set; } = string.Empty;
    }

    /// <summary>
    /// A check with an outside system run when the button is taken (the host's IWorkflowExternalChecks, set up on the
    /// site, e.g. land records): what came back is recorded in the history and kept as reports.check_&lt;code&gt;.* for
    /// later conditions.
    /// </summary>
    public class ExternalCheckParams
    {
        /// <summary>The check's code as the site sets it up (e.g. "landrecords").</summary>
        public string Code { get; set; } = string.Empty;

        /// <summary>The action is refused when the check fails (not found, refused, no answer); otherwise it goes on and the failure is recorded.</summary>
        public bool Required { get; set; } = true;
    }

    /// <summary>
    /// A button that books the officer's time (an inspection, a field visit, a hearing): the date (and time) is asked in
    /// the dialog, and the booking is refused when that officer is already booked then.
    /// </summary>
    public class AppointmentParams
    {
        /// <summary>What is booked, e.g. "Field inspection".</summary>
        public string Label { get; set; } = "Appointment";

        /// <summary>date (whole days, <see cref="PerDay"/> a day) | dateTime (a start time and <see cref="DurationMinutes"/>).</summary>
        public string Mode { get; set; } = AppointmentModes.Date;

        /// <summary>For date: how many bookings an officer may have on one day.</summary>
        public int PerDay { get; set; } = 1;

        /// <summary>For dateTime: how long one booking takes.</summary>
        public int DurationMinutes { get; set; } = 60;

        /// <summary>Whose time is booked: actor (the officer pressing the button) | nextOfficer (the officer picked for the next step).</summary>
        public string Officer { get; set; } = AppointmentOfficers.Actor;

        /// <summary>The date must be given (otherwise it may be left empty and nothing is booked).</summary>
        public bool Required { get; set; } = true;

        /// <summary>Earliest day, in days from today (0 = today).</summary>
        public int MinDaysAhead { get; set; }

        /// <summary>Optional: latest day, in days from today.</summary>
        public int? MaxDaysAhead { get; set; }

        /// <summary>Optional: no bookings on Saturdays and Sundays.</summary>
        public bool SkipWeekends { get; set; }
    }

    /// <summary>
    /// Sets one field (column) of the application record. The host lists the fields it allows
    /// (IWorkflowSubjectFields); auto-generated and managed columns cannot be set.
    /// </summary>
    public class FieldUpdate
    {
        public string Field { get; set; } = string.Empty;

        /// <summary>value | empty | now | today | data | actor | actorName | remarks | number (see FieldSources).</summary>
        public string Source { get; set; } = FieldSources.Value;

        /// <summary>The fixed value (source "value") or the form answer path, e.g. "data.licenceNo" (source "data").</summary>
        public JsonElement? Value { get; set; }

        /// <summary>For now/today: how much to add (negative to subtract).</summary>
        public int? Offset { get; set; }

        /// <summary>For now/today: hours | days | months | years.</summary>
        public string? Unit { get; set; }
    }

    /// <summary>A document attached when an action is taken. The host stores the file; the workflow keeps the reference in the history.</summary>
    public class ActionDocumentParams
    {
        /// <summary>hidden | optional | required (<see cref="FieldModes"/>).</summary>
        public string Mode { get; set; } = FieldModes.Hidden;

        /// <summary>Shown above the upload box, e.g. "Verification report".</summary>
        public string? Label { get; set; }

        /// <summary>
        /// Optional: a report form whose latest saved copy on the application is offered as "Download … PDF" above the
        /// upload box, to sign and upload back (e.g. the plot-wise verification saved at an earlier button or step). The
        /// button is disabled until that report has been saved.
        /// </summary>
        public string? ReportFormId { get; set; }
    }

    /// <summary>
    /// Your own code for a dialog action (all optional; empty = the built-in dialog and endpoints). Addresses are
    /// inside this application: Web pages start with "/", API endpoints with "api/".
    /// <list type="bullet">
    /// <item>FormUrl: Web GET that returns the dialog form (query: subjectId, actionKey, mode, formId).</item>
    /// <item>SubmitUrl: Web POST the built-in dialog form posts to (instead of WorkflowTasks/SubmitAction).</item>
    /// <item>ApiUrl: API POST the built-in Web submit sends the standard request to. The workflow's own endpoint then
    /// refuses the action, so it can only be taken through your code (which sets FromOwnEndpoint).</item>
    /// </list>
    /// See docs/workflow_custom_actions.md.
    /// </summary>
    public class CustomHandling
    {
        public string? FormUrl { get; set; }
        public string? SubmitUrl { get; set; }
        public string? ApiUrl { get; set; }

        public bool IsEmpty => string.IsNullOrWhiteSpace(FormUrl) && string.IsNullOrWhiteSpace(SubmitUrl) && string.IsNullOrWhiteSpace(ApiUrl);

        /// <summary>True when the action may only be taken through the developer's API endpoint.</summary>
        public static bool RequiresOwnEndpoint(CustomHandling? custom) => !string.IsNullOrWhiteSpace(custom?.ApiUrl);
    }

    /// <summary>An action button offered on a step.</summary>
    public class ActionDefinition
    {
        public string Key { get; set; } = string.Empty;
        public string Kind { get; set; } = ActionKinds.Wired;
        public string Label { get; set; } = string.Empty;

        /// <summary>primary | secondary | danger | warning (UI hint)</summary>
        public string? Style { get; set; }

        /// <summary>Older setting: true = remarks required. <see cref="RemarksMode"/> takes precedence when set.</summary>
        public bool Remarks { get; set; }

        /// <summary>
        /// hidden | optional | required. Returning to the applicant, putting on hold and rejecting (a wired action into
        /// an End that rejects or cancels) always require remarks (see WorkflowActionCatalog.RemarksMode).
        /// </summary>
        public string? RemarksMode { get; set; }

        /// <summary>Optional: a document the officer attaches with the action (e.g. verification report).</summary>
        public ActionDocumentParams? Document { get; set; }

        /// <summary>Marks the application approved (IsApproved) when taken.</summary>
        public bool FinalApproval { get; set; }

        /// <summary>For applicant returns and hold: the officer selects which fields the applicant may edit.</summary>
        public bool PickFields { get; set; }

        /// <summary>With PickFields: the fields the officer may choose from (empty = every field of the form).</summary>
        public List<string> PickableFields { get; set; } = new();

        /// <summary>
        /// hidden | optional | required: whether the step's form (ReviewParams.StageFormId, e.g. an inspection report)
        /// is filled and saved with this action. Empty = hidden.
        /// </summary>
        public string? StageFormMode { get; set; }

        /// <summary>
        /// Optional: the action's own report form, filled in its dialog when the button is clicked (e.g. rejection reasons,
        /// hold details), instead of the step's form shown on the page. <see cref="StageFormMode"/> says whether it is
        /// optional or required. Saved in the history like the step's form.
        /// </summary>
        public string? FormId { get; set; }

        /// <summary>Heading of the action's own form in the dialog (default: the form name).</summary>
        public string? FormTitle { get; set; }

        /// <summary>
        /// Two-step button: after this "stay" button saves its own form, the dialog goes on to this other button of the
        /// step (e.g. download the saved form, upload the signed copy with remarks). That button is not shown on its own;
        /// once the form is saved, this button opens straight at the second step (with a way back to edit the form).
        /// </summary>
        public string? ThenAction { get; set; }

        /// <summary>
        /// The action's own form opens with the latest answers saved for it on this application (e.g. an earlier step's
        /// inspection report, to correct it); otherwise empty. Each save is a new entry in the history, so the earlier
        /// versions are kept, and later steps read the latest (reports.&lt;formId&gt;).
        /// </summary>
        public bool PrefillForm { get; set; }

        /// <summary>
        /// The action's own form starts from the application's answers to questions with the same names (a list's rows
        /// with their matching cells, e.g. one valuation row per plot the applicant entered), while it has nothing saved.
        /// </summary>
        public bool PrefillFromApplication { get; set; }

        /// <summary>With <see cref="PrefillFromApplication"/>: questions (and list columns) named differently in the report form.</summary>
        public List<PrefillMapping> PrefillMappings { get; set; } = new();

        /// <summary>Optional: suggested answers of the action's own form (see <see cref="FieldSuggestion"/>).</summary>
        public List<FieldSuggestion> Suggestions { get; set; } = new();

        /// <summary>Optional: the button books an officer's time (see <see cref="AppointmentParams"/>).</summary>
        public AppointmentParams? Appointment { get; set; }

        /// <summary>Optional: the button checks with an outside system first (see <see cref="ExternalCheckParams"/>).</summary>
        public ExternalCheckParams? ExternalCheck { get; set; }

        /// <summary>
        /// For applicant returns and hold: what the applicant may change (<see cref="ApplicantChangeScopes"/>). Null /
        /// "form": the form (all of it, or the fields ticked with <see cref="PickFields"/>). "payment": nothing but the
        /// fee (e.g. upload another bank receipt); the form stays read-only.
        /// </summary>
        public string? ApplicantMayChange { get; set; }

        /// <summary>
        /// At a step that verifies offline payments (ReviewParams.VerifiesOfflinePayments): what this button does to
        /// the bank receipts awaiting verification (<see cref="ReceiptOutcomes"/>). Null: approving buttons accept
        /// them; returns, hold and rejecting buttons reject them; a return for the payment only rejects them; other
        /// buttons leave them waiting.
        /// </summary>
        public string? ReceiptOutcome { get; set; }

        /// <summary>
        /// The button is offered but disabled until this holds (e.g. reports.checklist.complete = true), with
        /// <see cref="EnabledWhenMessage"/> as the reason. <see cref="Condition"/> hides a button instead.
        /// </summary>
        public ConditionExpression? EnabledWhen { get; set; }

        /// <summary>Shown while <see cref="EnabledWhen"/> does not hold (default: "Not available yet for this application.").</summary>
        public string? EnabledWhenMessage { get; set; }

        /// <summary>
        /// The button is disabled until every document the step checks (ReviewParams.DocumentChecks) has a check that
        /// counts (Verified, or another status marked OK) for the file as it is now. E.g. forward.
        /// </summary>
        public bool RequireDocumentsVerified { get; set; }

        /// <summary>
        /// For returns and holds at a step that checks documents: a re-upload request. At least one document must be
        /// marked with a problem, and the applicant may change only those (plus any fields picked). Any return or hold
        /// sends the marked documents anyway (statuses and remarks join the remarks); without this a return of the whole
        /// form stays whole.
        /// </summary>
        public bool ReturnCheckedDocuments { get; set; }

        /// <summary>Remarks, when given, must have at least this many characters (e.g. 8).</summary>
        public int? RemarksMinLength { get; set; }

        /// <summary>
        /// The button is refused while a fee of the application is not settled: a bank receipt awaiting verification,
        /// or one not accepted with the fee still unpaid (checked by the host's IWorkflowActionGuard). E.g. approve.
        /// </summary>
        public bool RequirePaidFees { get; set; }

        /// <summary>
        /// At a step whose officer assesses a fee (ReviewParams.FeeAssessment): the button is refused until the fee is
        /// assessed (saved at least once; checked by the host's IWorkflowActionGuard). E.g. forward after inspection.
        /// </summary>
        public bool RequireFeeAssessment { get; set; }

        /// <summary>For applicant returns and hold: where resubmission goes (defaults to the returning step).</summary>
        public string? ResubmitTo { get; set; }

        /// <summary>
        /// For applicant returns and hold: step (default; back to <see cref="ResubmitTo"/> or the returning step and its
        /// officer) | start (the workflow starts again, as a fresh submission). See <see cref="ResubmitModes"/>.
        /// </summary>
        public string? ResubmitMode { get; set; }

        /// <summary>
        /// For wired and chooseStep buttons leading to an officer step assigned by role / permission: the officer picks
        /// who acts there, from the officers eligible for it (hidden / null: no; optional; required). The task is then
        /// assigned to the one picked; left empty (optional) the step assigns as usual.
        /// </summary>
        public string? PickNextOfficer { get; set; }

        /// <summary>For chooseStep: "visited" or "list".</summary>
        public string? Allowed { get; set; }

        /// <summary>For chooseStep with Allowed = "list".</summary>
        public List<string> Targets { get; set; } = new();

        /// <summary>For consult: roles the officer may mark the application to.</summary>
        public List<string> AllowedRoles { get; set; } = new();

        /// <summary>For transfer: who the officer may transfer to (null = officers eligible for this step).</summary>
        public TransferTargetParams? TransferTo { get; set; }

        /// <summary>
        /// For jurisdiction (transfer): the levels the officer may change (codes, e.g. "range", "beat", "district"); any
        /// level, across hierarchies. Empty: every level the application type's routing map names.
        /// </summary>
        public List<string> TransferLevels { get; set; } = new();

        /// <summary>
        /// For jurisdiction (transfer) with <see cref="TransferLevels"/>: the levels above a ticked level are offered too
        /// (ticking Location code gives District → Office → Location code). Null: yes. False: only the ticked levels; the
        /// levels above follow from the choice.
        /// </summary>
        public bool? TransferLevelsAbove { get; set; }

        /// <summary>
        /// For jurisdiction (transfer) with <see cref="TransferLevels"/>: the levels under a ticked one that the application
        /// has a value for are chosen again too (ticking Office also asks the Location code). Null: yes. False: they are
        /// cleared when a level above them changes.
        /// </summary>
        public bool? TransferLevelsBelow { get; set; }

        /// <summary>For jurisdiction (transfer): who approves the transfer before it happens (null / none: nobody).</summary>
        public TransferApprovalParams? TransferApproval { get; set; }

        /// <summary>For jurisdiction (transfer): tell the applicant where the application went (null: yes).</summary>
        public bool? TransferNotifyApplicant { get; set; }

        public string? ConfirmMessage { get; set; }

        /// <summary>
        /// For openPage: the host page the button opens. Tokens: {subjectId}, {formId}, {actionKey}. The host page takes
        /// over from there (the workflow does not move the application).
        /// </summary>
        public string? PageUrl { get; set; }

        /// <summary>
        /// For applicant returns and hold: optional custom status (utblWfStatuses, category Returned for correction or
        /// On hold) shown while the application is with the applicant. For stay: the status shown from then on while the
        /// application waits at the step (category of the step's waiting status, e.g. "Report prepared – awaiting signed
        /// copy"), until another action or step sets its own.
        /// </summary>
        public int? StatusCode { get; set; }

        /// <summary>Optional: the button is offered only when this condition holds (form data, subject fields, …).</summary>
        public ConditionExpression? Condition { get; set; }

        /// <summary>Optional: fields of the application set when the action is taken.</summary>
        public List<FieldUpdate> SetFields { get; set; } = new();

        /// <summary>Optional: your own dialog form, Web submit and/or API endpoint (see <see cref="CustomHandling"/>).</summary>
        public CustomHandling? Custom { get; set; }

        /// <summary>
        /// Optional: the user confirms the action with a one-time code sent to them (e.g. final approval). Null: no code.
        /// </summary>
        public ActionOtpParams? Otp { get; set; }
    }

    /// <summary>
    /// A one-time code the user enters to take an action (ActionDefinition.Otp). Everything is optional; the defaults
    /// are a 6-digit code valid for 5 minutes, 3 tries, a new one after 60 seconds, by the first provider.
    /// </summary>
    public class ActionOtpParams
    {
        /// <summary>The provider that sends it (IWorkflowOtpProvider.Key, e.g. "sms", "email" or your own); empty: the first one.</summary>
        public string? Channel { get; set; }

        /// <summary>4 to 10 characters (default 6).</summary>
        public int? Length { get; set; }

        /// <summary>digits (default) | letters | alphanumeric (<see cref="OtpCharacterSets"/>).</summary>
        public string? Characters { get; set; }

        /// <summary>Minutes the code can be used (1 to 60, default 5).</summary>
        public int? ValidMinutes { get; set; }

        /// <summary>Wrong tries before a new code is needed (1 to 10, default 3).</summary>
        public int? MaxAttempts { get; set; }

        /// <summary>Seconds before another code can be sent (0 to 600, default 60).</summary>
        public int? ResendSeconds { get; set; }

        /// <summary>
        /// The text sent, with {code}, {minutes}, {action}, {number} (application number) and {step}. Default:
        /// "{code} is your OTP to {action} application {number}. It is valid for {minutes} minutes. Do not share it."
        /// </summary>
        public string? Message { get; set; }

        /// <summary>Optional: the template id the SMS operator registered for <see cref="Message"/> (e.g. DLT in India).</summary>
        public string? TemplateId { get; set; }

        public const int DefaultLength = 6, DefaultValidMinutes = 5, DefaultMaxAttempts = 3, DefaultResendSeconds = 60;
        public const string DefaultMessage = "{code} is your OTP to {action} application {number}. It is valid for {minutes} minutes. Do not share it.";

        public int LengthOrDefault => Length ?? DefaultLength;
        public string CharactersOrDefault => string.IsNullOrWhiteSpace(Characters) ? OtpCharacterSets.Digits : Characters.Trim();
        public int ValidMinutesOrDefault => ValidMinutes ?? DefaultValidMinutes;
        public int MaxAttemptsOrDefault => MaxAttempts ?? DefaultMaxAttempts;
        public int ResendSecondsOrDefault => ResendSeconds ?? DefaultResendSeconds;
    }

    /// <summary>
    /// Any step may set "statusCode": a custom status (utblWfStatuses) shown while the application is at that step.
    /// It is used only when its category matches the workflow status and it is shared or belongs to the service.
    /// </summary>
    public class HostStatusParams
    {
        public int? StatusCode { get; set; }
    }

    /// <summary>
    /// Officers of a step check each uploaded document (a status and remarks); a check counts only for the file it was
    /// made on. Each step keeps its own checks.
    /// </summary>
    public class DocumentCheckParams
    {
        /// <summary>The upload questions checked (empty: every document the applicant uploaded).</summary>
        public List<string> Fields { get; set; } = new();

        /// <summary>The statuses offered (empty: <see cref="DefaultStatuses"/>); at least one must be OK.</summary>
        public List<DocumentCheckStatus> Statuses { get; set; } = new();

        /// <summary>A status that is not OK needs remarks (default yes).</summary>
        public bool ProblemRemarksRequired { get; set; } = true;

        /// <summary>
        /// Checks of documents that did not change survive a resubmission (default). False: the step checks everything
        /// again after every resubmission.
        /// </summary>
        public bool KeepOnResubmit { get; set; } = true;

        /// <summary>Checks survive a change of jurisdiction (another office). Default: cleared, the new office checks again.</summary>
        public bool KeepOnTransfer { get; set; }

        public static readonly IReadOnlyList<DocumentCheckStatus> DefaultStatuses = new[]
        {
            new DocumentCheckStatus { Key = "verified", Label = "Verified", Ok = true },
            new DocumentCheckStatus { Key = "unclear", Label = "Not clear / unreadable" },
            new DocumentCheckStatus { Key = "wrong", Label = "Wrong document" },
            new DocumentCheckStatus { Key = "invalid", Label = "Expired or not valid" },
            new DocumentCheckStatus { Key = "other", Label = "Other (see remarks)" }
        };

        public IReadOnlyList<DocumentCheckStatus> StatusesOrDefault => Statuses.Count > 0 ? Statuses : DefaultStatuses;
    }

    public class DocumentCheckStatus
    {
        public string Key { get; set; } = string.Empty;
        public string Label { get; set; } = string.Empty;

        /// <summary>The document is fine (counts for RequireDocumentsVerified).</summary>
        public bool Ok { get; set; }
    }

    /// <summary>What the officer of a step may do to a fee they assess (ReviewParams.FeeAssessment).</summary>
    public class FeeAssessmentSettings
    {
        /// <summary>The fee (payment purpose / event key), e.g. "licence-fee".</summary>
        public string Purpose { get; set; } = "payment";

        /// <summary>Heading shown to the officer (default "Fee assessment").</summary>
        public string? Label { get; set; }

        /// <summary>Change the amount of an item (worked out from the fee lines or assessed earlier).</summary>
        public bool CanChangeAmounts { get; set; } = true;

        /// <summary>Add items of their own (a charge and its amount), e.g. penalties, backlog, other charges.</summary>
        public bool CanAddItems { get; set; } = true;

        /// <summary>Remove items (worked out or added earlier).</summary>
        public bool CanRemoveItems { get; set; }

        /// <summary>Exempt items with a reason (charged as nothing; shown with what they would have been).</summary>
        public bool CanExempt { get; set; }

        /// <summary>Go back to the fee worked out from the fee lines (the assessments stay in the history).</summary>
        public bool CanRecalculate { get; set; }

        /// <summary>Optional charges offered when adding an item (the officer may still type another).</summary>
        public List<string> SuggestedItems { get; set; } = new();
    }

    public class ReviewParams
    {
        public AssignmentParams Assign { get; set; } = new();

        /// <summary>Optional: the officers check each uploaded document (null: no document checks).</summary>
        public DocumentCheckParams? DocumentChecks { get; set; }
        public int? SlaHours { get; set; }

        /// <summary>readOnly | editable</summary>
        public string FormAccess { get; set; } = "readOnly";

        /// <summary>With FormAccess editable: the fields the officer may change (empty = the whole form).</summary>
        public List<string> EditableFields { get; set; } = new();

        /// <summary>
        /// Optional host form the officer fills at this step (e.g. inspection report), shown below the application.
        /// Each action says whether it is required, optional or not asked (ActionDefinition.StageFormMode).
        /// </summary>
        public string? StageFormId { get; set; }

        /// <summary>Heading of the step form on the application page (default: the form's name).</summary>
        public string? StageFormTitle { get; set; }

        /// <summary>
        /// The step's form starts from the application's answers to questions with the same names (a list's rows with
        /// their matching cells), until it is first saved; the officer completes the rest (e.g. a rate per plot).
        /// </summary>
        public bool StageFormFromApplication { get; set; }

        /// <summary>With <see cref="StageFormFromApplication"/>: questions (and list columns) named differently in the report form.</summary>
        public List<PrefillMapping> StageFormMappings { get; set; } = new();

        /// <summary>Optional: suggested answers of the step's report form (see <see cref="FieldSuggestion"/>).</summary>
        public List<FieldSuggestion> StageFormSuggestions { get; set; } = new();

        /// <summary>
        /// Officers must pull an application from the pool before they can act on it. Pulling assigns it to them
        /// and sets the status to In progress. Applications that come back to a known officer need no pulling.
        /// </summary>
        public bool RequirePull { get; set; }

        /// <summary>Button text for pulling (default "Pull application").</summary>
        public string? PullLabel { get; set; }

        /// <summary>With RequirePull: the officer who pulled an application may put it back in the pool.</summary>
        public bool AllowRelease { get; set; }

        /// <summary>Button text for releasing (default "Release application").</summary>
        public string? ReleaseLabel { get; set; }

        /// <summary>
        /// Officers of this step verify bank receipts of fees paid offline (ATOGRegistration.Payment): approving accepts the
        /// receipt, returning to the applicant or rejecting rejects it (with the remarks). The workflow only passes this
        /// on (ActionTakenPayload); the host's handler does the verifying.
        /// </summary>
        public bool VerifiesOfflinePayments { get; set; }

        /// <summary>With VerifiesOfflinePayments: only receipts of this fee (purpose); empty = any.</summary>
        public string? OfflinePaymentPurpose { get; set; }

        /// <summary>
        /// The officer of this step assesses a fee (ATOGRegistration.Payment): they see it worked out from the fee lines, or as
        /// assessed earlier, and may change it as allowed here; what they save fixes the fee. Null: no assessment.
        /// </summary>
        public FeeAssessmentSettings? FeeAssessment { get; set; }

        /// <summary>
        /// Optional: who may reassign applications waiting at this step (pulled by an officer or still in the pool) to
        /// another officer eligible for it. Null = nobody.
        /// </summary>
        public ReassignParams? Reassign { get; set; }

        /// <summary>
        /// Optional: who may take the application back from this step's officer to their own step (see
        /// <see cref="TakeBackParams"/>). Null: nobody.
        /// </summary>
        public TakeBackParams? TakeBack { get; set; }

        public List<ActionDefinition> Actions { get; set; } = new();
    }

    /// <summary>
    /// A fixed applicant stage that every application passes (upload documents, acknowledge, correct). Reached by a
    /// connection (from a step, or a review's wired button); for ad-hoc corrections a review's "Return to applicant"
    /// button needs no step.
    /// </summary>
    public class ApplicantActionParams
    {
        /// <summary>correction | upload | acknowledge | provide: sets the applicant's button and default message.</summary>
        public string Kind { get; set; } = ApplicantActionKinds.Correction;
        public string? Instructions { get; set; }
        public List<string> EditableFields { get; set; } = new();
        public int? DeadlineDays { get; set; }

        /// <summary>When the deadline passes: "remind" (keep waiting, send reminders) or "expire" (follow the Expired connection).</summary>
        public string OnDeadline { get; set; } = DeadlineBehaviours.Remind;

        /// <summary>
        /// How the application is shown while with the applicant: ReturnedToApplicant, OnHold, or PendingWithApplicant
        /// (a step of the process, e.g. provide documents or pay fees, not counted as a return).
        /// </summary>
        public WfStatus Status { get; set; } = WfStatus.ReturnedToApplicant;
    }

    public class UpdateFieldsParams
    {
        public List<FieldUpdate> SetFields { get; set; } = new();
    }

    /// <summary>
    /// Waits for something that happens outside the workflow (a payment, an inspection report, an NOC…), reported by
    /// the web application with IWorkflowEngine.SignalEventAsync. The step can sit anywhere. It passes straight through
    /// when the event was already reported for this application or <see cref="DoneWhen"/> holds on arrival.
    /// </summary>
    public class WaitForEventParams
    {
        /// <summary>Event the web application reports, e.g. "payment". Letters, digits, '-' and '_'.</summary>
        public string EventKey { get; set; } = "payment";

        /// <summary>What is awaited, shown to users (e.g. "Licence fee").</summary>
        public string Label { get; set; } = "Payment";

        public string? Instructions { get; set; }

        /// <summary>The applicant does it (pays, uploads): it shows as their action and they get the reminders.</summary>
        public bool ApplicantActs { get; set; } = true;

        /// <summary>Workflow status while waiting (see WaitForEventHandler.WaitStatuses).</summary>
        public WfStatus WaitStatus { get; set; } = WfStatus.UnderReview;

        /// <summary>Optional: already done on arrival when this holds (e.g. subject.paymentStatus = Paid).</summary>
        public ConditionExpression? DoneWhen { get; set; }

        /// <summary>Optional: reminders start after this many hours.</summary>
        public int? DeadlineHours { get; set; }

        /// <summary>
        /// A fee paid at the bank: officers with these roles (covering the application at <see cref="ReceiptVerifierLevel"/>
        /// when set) accept or return the bank receipt at Bank Receipts while the application waits here; accepting it
        /// pays the fee and moves the application on. Empty: only the payment register verifies it. An online payment
        /// passes straight through either way.
        /// </summary>
        public List<string> ReceiptVerifierRoles { get; set; } = new();

        /// <summary>Optional jurisdiction level code (e.g. "district", "office") the verifier must cover.</summary>
        public string? ReceiptVerifierLevel { get; set; }

        /// <summary>
        /// Optional: the officer who last acted at this officer step (e.g. the one who handled the application) verifies
        /// the bank receipt, besides any officer of <see cref="ReceiptVerifierRoles"/>.
        /// </summary>
        public string? ReceiptVerifierStepId { get; set; }

        /// <summary>
        /// Optional "stay" buttons officers may use while the application waits here (e.g. "Waive charges", "Add note"):
        /// they record without moving it. Offered to officers with <see cref="OfficerRoles"/> (covering the application
        /// at <see cref="OfficerLevel"/> when set).
        /// </summary>
        public List<ActionDefinition> OfficerActions { get; set; } = new();
        public List<string> OfficerRoles { get; set; } = new();
        public string? OfficerLevel { get; set; }
    }

    /// <summary>
    /// Waits a number of days, e.g. a 20-day objection period or a one-month notice. Counts from arrival or from the
    /// latest of some date fields; while a date is still empty it waits for it. Officers chosen by <see cref="Assign"/>
    /// may end it early with one of its <see cref="Actions"/> (e.g. "Record objection"); otherwise it moves on along
    /// "elapsed" when the days have passed.
    /// </summary>
    public class WaitPeriodParams
    {
        public int Days { get; set; } = 20;

        /// <summary>arrival | fields (<see cref="WaitPeriodStarts"/>).</summary>
        public string CountFrom { get; set; } = WaitPeriodStarts.Arrival;

        /// <summary>For fields: date paths, e.g. "data.noticeIssuedOn", "reports.&lt;formId&gt;.publishedOn"; the latest one counts.</summary>
        public List<string> DateFields { get; set; } = new();

        /// <summary>Workflow status while waiting (see WaitForEventHandler.WaitStatuses).</summary>
        public WfStatus WaitStatus { get; set; } = WfStatus.UnderReview;

        public string? Instructions { get; set; }

        /// <summary>With early actions: the officers who may take them.</summary>
        public AssignmentParams Assign { get; set; } = new();

        /// <summary>Optional wired buttons that end the period early (each needs its arrow).</summary>
        public List<ActionDefinition> Actions { get; set; } = new();
    }

    public class GenerateDocumentParams
    {
        public string DocumentLabel { get; set; } = "Certificate";
        public AssignmentParams Assign { get; set; } = new();
        public int? SlaHours { get; set; }

        /// <summary>Optional: your own code for "Mark generated" (see <see cref="CustomHandling"/>).</summary>
        public CustomHandling? Custom { get; set; }
    }

    public class ConditionParams
    {
        public List<ConditionCase> Cases { get; set; } = new();
    }

    public class ConditionCase
    {
        public string Key { get; set; } = string.Empty;
        public string? Label { get; set; }
        public ConditionExpression When { get; set; } = new();
    }

    /// <summary>
    /// Either a group ({ all: [...] } / { any: [...] }) or a rule ({ field, op, value }).
    /// Field paths: "data.x.y" (form data), "subject.districtId|blockId|gpuId|number", "instance.isApproved", "vars.name".
    /// </summary>
    public class ConditionExpression
    {
        public List<ConditionExpression>? All { get; set; }
        public List<ConditionExpression>? Any { get; set; }
        public string? Field { get; set; }

        /// <summary>eq | neq | gt | gte | lt | lte | contains | in | notIn | empty | notEmpty</summary>
        public string? Op { get; set; }

        public JsonElement? Value { get; set; }

        /// <summary>
        /// For a list answer (rows of a dynamic panel or matrix, a matrix's answered rows, chosen answers, files): what
        /// is compared instead of the answer itself, one of <see cref="ConditionMeasures"/>. Null: the answer itself.
        /// </summary>
        public string? Measure { get; set; }

        /// <summary>For sum / min / max / avg / anyRow / everyRow: the column (question) of each row; empty: the item itself.</summary>
        public string? Column { get; set; }

        /// <summary>Only the rows this holds for are measured; its fields are the row's columns (e.g. { field: "age", op: "gte", value: 18 }).</summary>
        public ConditionExpression? Where { get; set; }
    }

    /// <summary>What a rule measures of a list answer (<see cref="ConditionExpression.Measure"/>).</summary>
    public static class ConditionMeasures
    {
        /// <summary>The number of rows / items (matching the row filter).</summary>
        public const string Count = "count";
        public const string Sum = "sum";
        public const string Min = "min";
        public const string Max = "max";
        public const string Avg = "avg";

        /// <summary>At least one row's column holds the rule (op / value).</summary>
        public const string AnyRow = "anyRow";

        /// <summary>Every row's column holds the rule; false when there are no rows.</summary>
        public const string EveryRow = "everyRow";

        public static readonly IReadOnlySet<string> All = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
            { Count, Sum, Min, Max, Avg, AnyRow, EveryRow };
    }

    /// <summary>
    /// The first message of a Notify step (its other messages are <see cref="Messages"/>, e.g. the applicant on one DLT
    /// template and the officers on another).
    /// </summary>
    public class NotifyParams : NotifyMessage
    {
        /// <summary>Older workflows: applicant | role. Used when <see cref="NotifyMessage.To"/> is empty.</summary>
        public string Recipients { get; set; } = NotifyRecipients.Applicant;

        /// <summary>More messages sent by the step, each to its own people with its own texts and DLT template.</summary>
        public List<NotifyMessage> Messages { get; set; } = new();

        /// <summary>The recipients in effect: <see cref="NotifyMessage.To"/>, else the older single choice.</summary>
        [System.Text.Json.Serialization.JsonIgnore]
        public override IReadOnlyList<string> RecipientsOrDefault =>
            To.Count > 0 ? To : new[] { string.IsNullOrWhiteSpace(Recipients) ? NotifyRecipients.Applicant : Recipients };

        /// <summary>Every message the step sends: this one first, then <see cref="Messages"/>.</summary>
        public IEnumerable<NotifyMessage> AllMessages() => new NotifyMessage[] { this }.Concat(Messages.Where(m => m != null));

        /// <summary>A step sending <paramref name="messages"/> (the first becomes the step's own), e.g. a workflow notification.</summary>
        public static NotifyParams Of(IReadOnlyList<NotifyMessage> messages)
        {
            var first = messages.Count == 0 ? new NotifyParams()
                : Services.WorkflowJson.Deserialize<NotifyParams>(Services.WorkflowJson.Serialize(messages[0])) ?? new NotifyParams();
            first.Messages = messages.Skip(1).ToList();
            return first;
        }
    }

    /// <summary>One message of a Notify step or workflow notification: who is told, how, and what it says.</summary>
    public class NotifyMessage
    {
        /// <summary>Who is told, any of <see cref="NotifyRecipients"/> (e.g. the officer who acted and the next officer).</summary>
        public List<string> To { get; set; } = new();

        /// <summary>For role: the roles (optionally with <see cref="Permission"/>).</summary>
        public List<string> Roles { get; set; } = new();

        /// <summary>For role: a permission they must also hold (optional).</summary>
        public string? Permission { get; set; }

        /// <summary>For role: only those covering the application at this jurisdiction level (code); null: everyone with the role.</summary>
        public string? JurisdictionLevel { get; set; }

        /// <summary>For role, older workflows: the zone level standing for <see cref="JurisdictionLevel"/>.</summary>
        public WfZoneLevel ZoneLevel { get; set; } = WfZoneLevel.State;

        /// <summary>For stepOfficer: the officer step whose officer is told (who last acted there, else who has it).</summary>
        public string? StepNodeId { get; set; }

        /// <summary>For user: the user told.</summary>
        public string? UserId { get; set; }

        /// <summary>For user: the user's name when picked (display only).</summary>
        public string? UserName { get; set; }

        /// <summary>
        /// Subject and message (email, Sikkim GO). Fill-ins (<see cref="NotifyFillIns"/>): {number}, {service},
        /// {applicant}, {actor}, {action}, {remarks}, {date}, {name}, {link}, {appointment.date|time|title|officer} and
        /// any value conditions read, e.g. {data.plotNo} or {reports.siteReport.visitDate}.
        /// </summary>
        public string? Subject { get; set; }
        public string Message { get; set; } = string.Empty;

        /// <summary>How it is sent, any of <see cref="NotifyChannels"/>; empty: every channel the host has switched on.</summary>
        public List<string> Channels { get; set; } = new();

        /// <summary>
        /// The SMS, word for word as registered on DLT, with the same fill-ins (each cut to 30 characters, as DLT
        /// variables allow). Empty: the host's SMS text for Notify steps (Workflow:Notifications:Sms:Templates).
        /// </summary>
        public string? SmsText { get; set; }

        /// <summary>The DLT template id of <see cref="SmsText"/>.</summary>
        public string? SmsTemplateId { get; set; }

        /// <summary>
        /// For applicant: the questions of the application form holding the applicant's mobile, email and name (names
        /// like "mobileNo" or paths like data.owner.mobile), for forms filled on behalf of a citizen (VLE, officer).
        /// Empty: the contact of the account that filed the application.
        /// </summary>
        public string? ApplicantMobileField { get; set; }
        public string? ApplicantEmailField { get; set; }
        public string? ApplicantNameField { get; set; }

        /// <summary>With those questions: <see cref="NotifyApplicantContact"/> (default formFirst).</summary>
        public string? ApplicantContact { get; set; }

        /// <summary>The form paths of the applicant's contact questions (data.&lt;question&gt;), null when not named.</summary>
        public static string? FormPath(string? field)
        {
            var name = field?.Trim();
            if (string.IsNullOrEmpty(name))
                return null;
            return name.StartsWith("data.", StringComparison.OrdinalIgnoreCase) ? name : "data." + name;
        }

        /// <summary>The recipients in effect.</summary>
        [System.Text.Json.Serialization.JsonIgnore]
        public virtual IReadOnlyList<string> RecipientsOrDefault => To;
    }

    public class EndParams
    {
        public WfStatus Outcome { get; set; } = WfStatus.Completed;

        /// <summary>Optional overrides offered on applications that finished here (e.g. reject or cancel an approved application).</summary>
        public List<EndActionDefinition> AfterEndActions { get; set; } = new();

        /// <summary>Optional: fields of the application set when it finishes here.</summary>
        public List<FieldUpdate> SetFields { get; set; } = new();
    }

    /// <summary>A button offered on a finished application.</summary>
    public class EndActionDefinition
    {
        public string Key { get; set; } = string.Empty;
        public string Label { get; set; } = string.Empty;

        /// <summary>
        /// status: sets Outcome, revokes approval, remarks required | openPage: opens PageUrl and the host takes over |
        /// reopen: undo, the application goes back to TargetNodeId (default: the step that finished it), remarks required |
        /// edit: the application's form opens with only <see cref="EditableFields"/> open; the change is recorded |
        /// issue: issues the licence / documents set to "when a workflow button is taken" with this key; nothing else
        /// changes, offered until taken once.
        /// </summary>
        public string Behaviour { get; set; } = EndActionBehaviours.Status;

        /// <summary>For reopen: the officer step it goes back to; empty = the step that sent it to this End.</summary>
        public string? TargetNodeId { get; set; }

        /// <summary>Optional: fields of the application set when the action is taken.</summary>
        public List<FieldUpdate> SetFields { get; set; } = new();

        /// <summary>For status: Rejected or Cancelled.</summary>
        public WfStatus Outcome { get; set; } = WfStatus.Rejected;

        /// <summary>For openPage: the host page (tokens {subjectId}, {formId}, {actionKey}). For edit: another edit page (optional).</summary>
        public string? PageUrl { get; set; }

        /// <summary>For edit: the questions that may change after the end (the host keeps every other answer).</summary>
        public List<string> EditableFields { get; set; } = new();

        /// <summary>For edit: the licence and documents already issued print the changed answers too.</summary>
        public bool RefreshDocuments { get; set; }

        /// <summary>For openPage: remarks are required when the host page reports the action back.</summary>
        public bool Remarks { get; set; }

        /// <summary>Optional host status to show after the action (see <see cref="HostStatusParams"/>).</summary>
        public int? StatusCode { get; set; }

        /// <summary>Optional: offered only when this condition holds.</summary>
        public ConditionExpression? Condition { get; set; }

        /// <summary>primary | secondary | danger | warning (UI hint)</summary>
        public string? Style { get; set; }

        /// <summary>Who may take the action: any of these roles and/or this permission key (at least one is required).</summary>
        public List<string> Roles { get; set; } = new();
        public string? Permission { get; set; }

        public string? ConfirmMessage { get; set; }

        /// <summary>Optional, not for openPage: your own code for the action (see <see cref="CustomHandling"/>).</summary>
        public CustomHandling? Custom { get; set; }

        /// <summary>Optional, not for openPage: a document attached with the action.</summary>
        public ActionDocumentParams? Document { get; set; }
    }
}
