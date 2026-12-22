using System.ComponentModel.DataAnnotations;

namespace Platform.Application.DTOs
{
    /// <summary>Workflow state of an application in the applications list, and what the current user can do on it.</summary>
    public class ApplicationWorkflowInfoDto
    {
        /// <summary>Workflow status number (see the workflow engine's WfStatus).</summary>
        public int Status { get; set; }
        public string StatusLabel { get; set; } = string.Empty;

        /// <summary>Badge colour of the status shown (workflow status catalog).</summary>
        public string StatusColor { get; set; } = "secondary";
        public bool IsOnHold { get; set; }
        public string? Stage { get; set; }
        public bool IsApproved { get; set; }
        public bool IsFinished { get; set; }

        /// <summary>The workflow ended with an approved or completed outcome, not rejection, withdrawal or cancellation.</summary>
        public bool IsSuccessfullyFinished { get; set; }

        /// <summary>The current user has a task on this application (assigned to them, or waiting in a pool they belong to).</summary>
        public bool NeedsMyAction { get; set; }
        public Guid? TaskId { get; set; }

        /// <summary>1 officer review, 2 applicant correction, 3 payment, 4 generation, 5 marked for remarks.</summary>
        public int? TaskType { get; set; }
        public bool IsOverdue { get; set; }

        /// <summary>The user's Wait for Event task awaits a fee that can be paid online: its purpose (offers "Pay").</summary>
        public string? PaymentPurpose { get; set; }

        /// <summary>The user's Wait for Event fee was paid at the bank; its receipt waits for an officer (no "Pay").</summary>
        public bool ReceiptAwaitingVerification { get; set; }

        /// <summary>
        /// The user verifies a bank receipt of this application: a Wait for Event step's receipt verifier, or the officer
        /// of a step that verifies offline payments (offers "Verify BR").
        /// </summary>
        public bool CanVerifyReceipt { get; set; }

        /// <summary>On an Applicant Action step: correction | upload | acknowledge (null on a reviewer's return).</summary>
        public string? ApplicantKind { get; set; }

        /// <summary>The form may be edited now (applicant correction, or an officer step with editable form access).</summary>
        public bool CanEdit { get; set; }

        /// <summary>Label for the certificate/licence on generation steps.</summary>
        public string? DocumentLabel { get; set; }

        /// <summary>Generation steps: your own code for "Mark generated", if any.</summary>
        public WorkflowCustomHandlingDto? GenerateCustom { get; set; }

        public List<ApplicationWorkflowActionDto> Actions { get; set; } = new();
    }

    /// <summary>A button the workflow offers the current user (same shape as the workflow panel's actions).</summary>
    public class ApplicationWorkflowActionDto
    {
        public string Key { get; set; } = string.Empty;
        public string Kind { get; set; } = string.Empty;
        public string Label { get; set; } = string.Empty;
        public string? Style { get; set; }
        public bool RemarksRequired { get; set; }
        public bool PickFields { get; set; }

        /// <summary>With PickFields: the fields offered (empty = every field of the form).</summary>
        public List<string> PickableFields { get; set; } = new();

        /// <summary>
        /// hidden | optional | required: a report form is saved with this action, its own (<see cref="FormId"/>, filled in
        /// the dialog) or else the step's form on the page (e.g. inspection report).
        /// </summary>
        public string StageFormMode { get; set; } = "hidden";

        /// <summary>The action's own report form (e.g. rejection reasons), opened in its dialog; null = the step's form.</summary>
        public string? FormId { get; set; }
        public string? FormTitle { get; set; }

        public bool FinalApproval { get; set; }
        public string? ConfirmMessage { get; set; }
        public List<ApplicationWorkflowStepDto> TargetSteps { get; set; } = new();

        /// <summary>For kind "openPage": the page the button opens (tokens {subjectId}, {formId}, {actionKey}).</summary>
        public string? PageUrl { get; set; }

        /// <summary>Your own dialog form, Web submit and/or API endpoint for the action, if any.</summary>
        public WorkflowCustomHandlingDto? Custom { get; set; }

        /// <summary>hidden | optional | required</summary>
        public string RemarksMode { get; set; } = "optional";

        /// <summary>hidden | optional | required: a document attached with the action (e.g. verification report).</summary>
        public string DocumentMode { get; set; } = "hidden";
        public string? DocumentLabel { get; set; }

        /// <summary>A report form whose latest saved copy is offered for download above the upload box (to sign and upload back).</summary>
        public string? DocumentReportFormId { get; set; }

        /// <summary>Two-step button: the button its dialog goes on to once its form is saved.</summary>
        public string? ThenAction { get; set; }

        /// <summary>This button is the second step of that button: not shown on its own.</summary>
        public string? SecondStepOf { get; set; }

        /// <summary>The button's own form is saved already (a two-step button opens at its second step).</summary>
        public bool OwnFormSaved { get; set; }

        /// <summary>"Change jurisdiction" (transfer): the levels it may change, top first, with the values now.</summary>
        public List<WorkflowTransferLevelDto> TransferLevels { get; set; } = new();

        /// <summary>"Change jurisdiction": none | role | user | chosen (the officer picks the approver).</summary>
        public string? ApprovalMode { get; set; }

        /// <summary>The officer picks who acts next: optional | required (null: no).</summary>
        public string? PickNextOfficer { get; set; }

        /// <summary>With PickNextOfficer on a wired button: the step the officer is picked for.</summary>
        public string? NextStepName { get; set; }

        /// <summary>The action's own form starts from these answers (the latest saved for it), when the designer says so.</summary>
        public string? FormDataJson { get; set; }

        /// <summary>The user confirms with a one-time code (null: none).</summary>
        public WorkflowActionOtpDto? Otp { get; set; }

        /// <summary>Offered but disabled: why (documents still to verify, a condition not met). Null: it can be taken.</summary>
        public string? BlockedReason { get; set; }

        /// <summary>Remarks, when given, need at least this many characters.</summary>
        public int? RemarksMinLength { get; set; }

        /// <summary>Questions of the action's own form filled with a suggested value, which the officer may change.</summary>
        public List<string> SuggestedFields { get; set; } = new();

        /// <summary>The button books an officer's time (inspection, visit…): what the dialog asks. Null: it does not.</summary>
        public WorkflowAppointmentSettingsDto? Appointment { get; set; }

        /// <summary>After-end "edit" actions: the questions that may change (every other answer is kept as it was).</summary>
        public List<string> EditableFields { get; set; } = new();

        /// <summary>After-end "edit" actions: the issued licence and documents print the changed answers too.</summary>
        public bool RefreshDocuments { get; set; }
    }

    /// <summary>What a page opened by an after-end action may save (IApplicationWorkflowBridge.GetPageActionScopeAsync).</summary>
    public class PageActionScopeDto
    {
        /// <summary>An "edit" action: only <see cref="EditableFields"/> may change. Otherwise the page may change any answer.</summary>
        public bool IsEdit { get; set; }
        public List<string> EditableFields { get; set; } = new();
        public bool RefreshDocuments { get; set; }
    }

    /// <summary>What the dialog asks for a button that books an officer's time.</summary>
    public class WorkflowAppointmentSettingsDto
    {
        public string Label { get; set; } = string.Empty;

        /// <summary>date | dateTime</summary>
        public string Mode { get; set; } = "date";
        public bool Required { get; set; }

        /// <summary>yyyy-MM-dd</summary>
        public string MinDate { get; set; } = string.Empty;
        public string? MaxDate { get; set; }
        public bool SkipWeekends { get; set; }
        public int DurationMinutes { get; set; }

        /// <summary>actor | nextOfficer</summary>
        public string Officer { get; set; } = "actor";
    }

    /// <summary>A booking of an officer's time on an application.</summary>
    public class WorkflowAppointmentDto
    {
        public long Id { get; set; }
        public string SubjectId { get; set; } = string.Empty;
        public string? SubjectNumber { get; set; }
        public string Title { get; set; } = string.Empty;
        public string? StepName { get; set; }
        public string? OfficerName { get; set; }
        public DateTime StartsOn { get; set; }
        public DateTime EndsOn { get; set; }
        public bool WholeDay { get; set; }
        public string? BookedByName { get; set; }
        public DateTime BookedOn { get; set; }
        public DateTime? CancelledOn { get; set; }
        public string? CancelReason { get; set; }

        public string When => WholeDay ? StartsOn.ToString("dd MMM yyyy") : $"{StartsOn:dd MMM yyyy HH:mm}–{EndsOn:HH:mm}";
    }

    /// <summary>The documents the officer's step checks (ReviewParams.DocumentChecks).</summary>
    public class WorkflowDocumentChecksDto
    {
        public bool CanCheck { get; set; }
        public string? Notice { get; set; }
        public bool ProblemRemarksRequired { get; set; }
        public List<WorkflowDocumentStatusDto> Statuses { get; set; } = new();
        public List<WorkflowDocumentCheckDto> Documents { get; set; } = new();
        public int Verified => Documents.Count(d => d.Ok);
    }

    public class WorkflowDocumentStatusDto
    {
        public string Key { get; set; } = string.Empty;
        public string Label { get; set; } = string.Empty;
        public bool Ok { get; set; }
    }

    public class WorkflowDocumentCheckDto
    {
        public string Field { get; set; } = string.Empty;
        public string Title { get; set; } = string.Empty;

        /// <summary>The uploaded files (name and address) to open.</summary>
        public List<WorkflowOptionDto> Files { get; set; } = new();
        public string? Status { get; set; }
        public string? StatusLabel { get; set; }
        public bool Ok { get; set; }
        public string? Remarks { get; set; }
        public string? CheckedBy { get; set; }
        public DateTime? CheckedOn { get; set; }
        public bool Changed { get; set; }

        /// <summary>Earlier steps' checks of the same file, e.g. "Operator: Verified".</summary>
        public List<string> OtherSteps { get; set; } = new();
    }

    /// <summary>Posted by the panel's document checklist.</summary>
    public class WorkflowDocumentCheckRequestDto
    {
        [System.ComponentModel.DataAnnotations.Required, System.ComponentModel.DataAnnotations.StringLength(100)]
        public string SubjectId { get; set; } = string.Empty;

        [System.ComponentModel.DataAnnotations.Required, System.ComponentModel.DataAnnotations.StringLength(200)]
        public string Field { get; set; } = string.Empty;

        [System.ComponentModel.DataAnnotations.StringLength(50)]
        public string? Status { get; set; }

        [System.ComponentModel.DataAnnotations.StringLength(1000)]
        public string? Remarks { get; set; }
    }

    /// <summary>A button's one-time code: how long it is and how long it can be used.</summary>
    public class WorkflowActionOtpDto
    {
        public string? Channel { get; set; }
        public int Length { get; set; }
        public string Characters { get; set; } = "digits";
        public int ValidMinutes { get; set; }
        public int ResendSeconds { get; set; }
    }

    /// <summary>A jurisdiction level a transfer may change (its choices: /WorkflowTasks/JurisdictionChoices).</summary>
    public class WorkflowTransferLevelDto
    {
        public string Code { get; set; } = string.Empty;
        public string Name { get; set; } = string.Empty;
        public string? ParentCode { get; set; }
        public string? ParentCurrentValue { get; set; }
        public string? CurrentValue { get; set; }
        public string? CurrentName { get; set; }
    }

    /// <summary>A transfer waiting for approval (or decided lately) on the application.</summary>
    public class WorkflowTransferRequestDto
    {
        public Guid Id { get; set; }
        public string ActionLabel { get; set; } = string.Empty;
        public string RequestedByName { get; set; } = string.Empty;
        public DateTime RequestedOn { get; set; }
        public string? Remarks { get; set; }
        public List<WorkflowTransferChangeDto> Changes { get; set; } = new();
        public string Status { get; set; } = string.Empty;
        public string? ApproverName { get; set; }
        public bool CanDecide { get; set; }
    }

    /// <summary>Posted by the action dialog's "Send code" (one-time code of a button).</summary>
    public class WorkflowSendOtpDto
    {
        [System.ComponentModel.DataAnnotations.Required, System.ComponentModel.DataAnnotations.StringLength(100)]
        public string SubjectId { get; set; } = string.Empty;

        [System.ComponentModel.DataAnnotations.Required, System.ComponentModel.DataAnnotations.StringLength(100)]
        public string ActionKey { get; set; } = string.Empty;

        [System.ComponentModel.DataAnnotations.StringLength(100)]
        public string? FormId { get; set; }
    }

    /// <summary>Posted by the panel's Approve / Reject of a transfer.</summary>
    public class WorkflowDecideTransferDto
    {
        public Guid RequestId { get; set; }
        public bool Approve { get; set; }

        [System.ComponentModel.DataAnnotations.StringLength(2000)]
        public string? Remarks { get; set; }
    }

    public class WorkflowTransferChangeDto
    {
        public string? Title { get; set; }
        public string? Old { get; set; }
        public string? New { get; set; }
    }

    /// <summary>A document stored for a workflow action (path under /uploads/documents/ and the original file name).</summary>
    public class WorkflowDocumentRefDto
    {
        public string Path { get; set; } = string.Empty;
        public string? FileName { get; set; }
    }

    /// <summary>
    /// Developer hooks of a workflow dialog action, set in the designer (docs/workflow_custom_actions.md).
    /// FormUrl: Web GET returning the dialog form; SubmitUrl: Web POST the dialog posts to; ApiUrl: API POST the
    /// built-in Web submit sends the workflow request to (the workflow's own endpoint then refuses the action).
    /// </summary>
    public class WorkflowCustomHandlingDto
    {
        public string? FormUrl { get; set; }
        public string? SubmitUrl { get; set; }
        public string? ApiUrl { get; set; }
    }

    public class ApplicationWorkflowStepDto
    {
        public string NodeId { get; set; } = string.Empty;
        public string Name { get; set; } = string.Empty;
    }

    /// <summary>Everything the workflow panel on a review page shows for the current user (rendered by _pvWorkflowPanel).</summary>
    /// <summary>A bank receipt (fee paid offline) the officer of this step verifies.</summary>
    public class WorkflowOfflineReceiptDto
    {
        public Guid TransactionId { get; set; }
        public string Purpose { get; set; } = string.Empty;
        public decimal Amount { get; set; }
        public string? ReceiptNumber { get; set; }
        public string? ChallanNumber { get; set; }
        public DateTime? PaidOn { get; set; }
        public string? Bank { get; set; }
        public string? ReceiptPath { get; set; }
        public string? ReceiptName { get; set; }

        /// <summary>
        /// The user verifies it with the dialog's Accept / Reject buttons: a Wait for Event step's receipt verifier (as at
        /// Bank Receipts), or the officer of a step that verifies offline payments (<see cref="AtStep"/>). Otherwise it
        /// is only shown (e.g. the applicant's own receipt).
        /// </summary>
        public bool VerifyHere { get; set; }

        /// <summary>
        /// Verified by the officer of the step the application is at ("Officers of this step verify fees paid offline"):
        /// accepting leaves the application at the step for its buttons; rejecting returns it to the applicant.
        /// </summary>
        public bool AtStep { get; set; }

        /// <summary>The step whose settings let the user verify it (shown in the dialog).</summary>
        public string? StepName { get; set; }
    }

    /// <summary>A step's fee assessment in the workflow panel (the officer who can act changes it as the step allows).</summary>
    public class WorkflowFeeAssessmentDto
    {
        public string SubjectId { get; set; } = string.Empty;
        public string Purpose { get; set; } = "payment";

        /// <summary>Shown to an officer who does not assess it at their step: no changes, history open.</summary>
        public bool ReadOnly { get; set; }
        public string Label { get; set; } = "Fee assessment";
        public bool CanChangeAmounts { get; set; }
        public bool CanAddItems { get; set; }
        public bool CanRemoveItems { get; set; }
        public bool CanExempt { get; set; }
        public bool CanRecalculate { get; set; }
        public List<string> SuggestedItems { get; set; } = new();
        public List<FeeAssessmentItemViewDto> Items { get; set; } = new();
        public decimal Total { get; set; }

        /// <summary>Assessed (otherwise worked out from the fee lines).</summary>
        public bool IsAssessed { get; set; }
        public string? CalculationError { get; set; }

        /// <summary>Why it cannot be changed now (paid, receipt awaiting verification); null: it can.</summary>
        public string? LockedReason { get; set; }
        public List<WorkflowFeeAssessmentHistoryDto> History { get; set; } = new();
    }

    public class FeeAssessmentItemViewDto
    {
        /// <summary>Stable id of the item (empty on a new one).</summary>
        [StringLength(50)]
        public string? Key { get; set; }

        [Required(ErrorMessage = "Name every charge.")]
        [StringLength(200, ErrorMessage = "A charge's name is at most 200 characters.")]
        public string Label { get; set; } = string.Empty;

        [Range(0, 10_000_000_000, ErrorMessage = "Enter an amount of ₹0 or more.")]
        public decimal Amount { get; set; }
        public bool Exempt { get; set; }

        [StringLength(500, ErrorMessage = "The exemption reason is at most 500 characters.")]
        public string? ExemptReason { get; set; }

        [StringLength(200, ErrorMessage = "A note is at most 200 characters.")]
        public string? Note { get; set; }

        /// <summary>Worked out from a fee line (Admin → Payment Settings).</summary>
        public bool FromFeeLine { get; set; }
    }

    public class WorkflowFeeAssessmentHistoryDto
    {
        public decimal Total { get; set; }
        public bool Recalculated { get; set; }
        public int ItemCount { get; set; }
        public string? Remarks { get; set; }
        public string? StepName { get; set; }
        public string? AssessedBy { get; set; }
        public DateTime AssessedOn { get; set; }
    }

    /// <summary>Saves the fee assessment of the step the officer acts at (Payments/SaveAssessment → api/payments/assessment).</summary>
    public class FeeAssessmentSaveDto
    {
        [Required, StringLength(450)]
        public string SubjectId { get; set; } = string.Empty;

        [Required, RegularExpression("^[a-z0-9_-]{1,50}$", ErrorMessage = "Unknown fee.")]
        public string Purpose { get; set; } = "payment";
        public List<FeeAssessmentItemViewDto> Items { get; set; } = new();

        /// <summary>Back to the fee worked out from the fee lines.</summary>
        public bool Recalculate { get; set; }

        [StringLength(1000, ErrorMessage = "Remarks are at most 1000 characters.")]
        public string? Remarks { get; set; }
    }

    public class WorkflowPanelDto
    {
        public string SubjectId { get; set; } = string.Empty;
        public string? Stage { get; set; }
        public bool IsFinished { get; set; }

        /// <summary>The user's task on the application, if any (same numbering as <see cref="ApplicationWorkflowInfoDto.TaskType"/>).</summary>
        public Guid? TaskId { get; set; }
        public int? TaskType { get; set; }
        public bool CanAct { get; set; }

        /// <summary>The officer may edit the form at this step.</summary>
        public bool FormEditable { get; set; }
        public string? DocumentLabel { get; set; }
        public WorkflowCustomHandlingDto? GenerateCustom { get; set; }

        /// <summary>A generation step whose licence / certificate is numbered automatically: no number is asked for.</summary>
        public bool NumberedAutomatically { get; set; }
        public bool IsOverdue { get; set; }

        /// <summary>The latest remarks that led to the user's task (e.g. why it was returned).</summary>
        public string? LastRemarks { get; set; }
        public string? LastRemarksBy { get; set; }
        public string? LastRemarksAction { get; set; }
        public string? Instructions { get; set; }

        /// <summary>The user's Wait for Event task awaits a fee that can be paid online: its purpose (offers "Pay now").</summary>
        public string? PaymentPurpose { get; set; }

        /// <summary>
        /// The bank receipt the applicant uploaded for the fee this application waits for, while an officer verifies
        /// it (shown to the applicant, view only; no "Pay now").
        /// </summary>
        public WorkflowOfflineReceiptDto? ReceiptAwaitingVerification { get; set; }

        /// <summary>Status shown while a bank receipt of the application waits for verification; else null.</summary>
        public string? PaymentStatus { get; set; }

        /// <summary>On an Applicant Action step: correction | upload | acknowledge (null on a reviewer's return).</summary>
        public string? ApplicantKind { get; set; }

        /// <summary>For a correction task: titles of the fields the applicant may correct (empty: the whole form).</summary>
        public List<string> EditableFields { get; set; } = new();

        /// <summary>Shown when the user has nothing to do on an application in progress.</summary>
        public string? WaitingMessage { get; set; }

        /// <summary>Buttons: the task's actions, or the after-end actions of a finished application.</summary>
        public List<ApplicationWorkflowActionDto> Actions { get; set; } = new();

        /// <summary>The form the officer fills at this step (e.g. inspection report), when they can act; else null.</summary>
        public WorkflowStageFormDto? StageForm { get; set; }

        /// <summary>Why the step's report form is not shown to this officer (not mapped to fill it), if so.</summary>
        public string? StageFormNotice { get; set; }

        /// <summary>
        /// Bank receipts waiting for this officer: of their step (approving accepts them, returning or rejecting rejects
        /// them), or of a Wait for Event step they verify receipts for (<see cref="WorkflowOfflineReceiptDto.VerifyHere"/>).
        /// </summary>
        public List<WorkflowOfflineReceiptDto> OfflineReceipts { get; set; } = new();

        /// <summary>The fee the officer of this step assesses, when they can act and the step assesses one; else null.</summary>
        public WorkflowFeeAssessmentDto? FeeAssessment { get; set; }

        /// <summary>
        /// Other fees of the application already assessed (at other steps), read-only for officers (not the applicant):
        /// what they approve, and who assessed it.
        /// </summary>
        public List<WorkflowFeeAssessmentDto> AssessedFees { get; set; } = new();

        /// <summary>The step checks each uploaded document (null: it does not).</summary>
        public WorkflowDocumentChecksDto? DocumentChecks { get; set; }

        /// <summary>Transfers of the application waiting for approval (and decided lately), for every viewer.</summary>
        public List<WorkflowTransferRequestDto> Transfers { get; set; } = new();

        /// <summary>The actions' own report forms (by form id), filled in the action's dialog when its button is clicked.</summary>
        public List<WorkflowStageFormDto> ActionForms { get; set; } = new();

        /// <summary>Newest first.</summary>
        public List<WorkflowHistoryEntryDto> History { get; set; } = new();

        /// <summary>
        /// "Processing details": the report forms saved on the application that this user may see, one per step and
        /// form in the order they were first filled, the latest version first with earlier ones after it.
        /// </summary>
        public List<WorkflowReportDto> Reports { get; set; } = new();

        /// <summary>Bookings of officers' time on this application (inspections, visits…), for officers; newest last.</summary>
        public List<WorkflowAppointmentDto> Appointments { get; set; } = new();
    }

    public class WorkflowHistoryEntryDto
    {
        /// <summary>The history entry (a saved report is downloaded by it).</summary>
        public long Id { get; set; }

        public string Label { get; set; } = string.Empty;
        public string ActorName { get; set; } = string.Empty;
        public DateTime PerformedOn { get; set; }
        public string? Remarks { get; set; }

        /// <summary>Document attached with the action, if any.</summary>
        public WorkflowDocumentRefDto? Document { get; set; }

        /// <summary>The step's form saved with the action (e.g. inspection report), if any.</summary>
        public WorkflowStageFormDto? StageForm { get; set; }

        /// <summary>"Changed details" entries: the answers changed (question title, before, after).</summary>
        public List<WorkflowFieldChangeDto> Changes { get; set; } = new();
    }

    /// <summary>A saved report form: who saved it, when, with which action; Earlier = previous versions of the same step.</summary>
    public class WorkflowReportDto
    {
        /// <summary>The history entry it was saved with (a saved report is downloaded by it).</summary>
        public long EntryId { get; set; }

        public WorkflowStageFormDto Form { get; set; } = new();
        public string ActorName { get; set; } = string.Empty;
        public DateTime PerformedOn { get; set; }
        public string? ActionLabel { get; set; }
        public List<WorkflowReportDto> Earlier { get; set; } = new();
    }

    public class WorkflowFieldChangeDto
    {
        public string Title { get; set; } = string.Empty;
        public string? Old { get; set; }
        public string? New { get; set; }
    }

    /// <summary>A step's form: its SurveyJS schema and answers (to fill in, or to show a saved report).</summary>
    public class WorkflowStageFormDto
    {
        public string FormId { get; set; } = string.Empty;
        public string Title { get; set; } = "Step form";
        public string SchemaJson { get; set; } = "{}";
        public string? DataJson { get; set; }

        /// <summary>Questions filled with a suggested value (DataJson has them), which the officer may change.</summary>
        public List<string> SuggestedFields { get; set; } = new();

        /// <summary>How it prints (Download PDF / Print of a saved report).</summary>
        public FormPrintSettingsDto Print { get; set; } = new();
    }
}
