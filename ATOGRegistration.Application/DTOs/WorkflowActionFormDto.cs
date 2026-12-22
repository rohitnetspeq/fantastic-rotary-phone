using Microsoft.AspNetCore.Http;
using System.ComponentModel.DataAnnotations;

namespace ATOGRegistration.Application.DTOs
{
    /// <summary>
    /// The officer's / applicant's workflow action dialog (approve, return, mark to, transfer, choose step, reject after
    /// the end, take back, mark certificate generated). Built on the server from the user's own panel actions; what is
    /// required depends on the action (remarks, step, officer), so those rules are rendered as unobtrusive attributes by
    /// the form and checked again by the workflow API. Derive from it for an action's own dialog with extra fields
    /// (docs/workflow_custom_actions.md).
    /// </summary>
    public class WorkflowActionFormDto
    {
        /// <summary>action | endAction | recall | generate | reassign | takeBack</summary>
        [Required]
        public string Mode { get; set; } = "action";

        [Required]
        public string SubjectId { get; set; } = string.Empty;

        public Guid? TaskId { get; set; }

        [Required]
        public string ActionKey { get; set; } = string.Empty;

        /// <summary>The form of the application (field titles for field-level returns).</summary>
        public string? FormId { get; set; }

        /// <summary>Stops a double click from acting twice.</summary>
        public string IdempotencyKey { get; set; } = Guid.NewGuid().ToString("N");

        [Display(Name = "Remarks")]
        [StringLength(2000, ErrorMessage = "At most 2000 characters.")]
        public string? Remarks { get; set; }

        [Display(Name = "Send to step")]
        public string? TargetNodeId { get; set; }

        [Display(Name = "Officer")]
        public string? TargetUserId { get; set; }

        /// <summary>Buttons that let the officer pick who acts at the next step.</summary>
        [Display(Name = "Next officer")]
        public string? NextOfficerId { get; set; }

        /// <summary>For buttons that book an officer's time: the day (yyyy-MM-dd) or day and time (yyyy-MM-ddTHH:mm).</summary>
        [Display(Name = "When")]
        public string? AppointmentOn { get; set; }

        /// <summary>Generation: the number is given automatically (licence rules), so the officer enters none.</summary>
        public bool NumberedAutomatically { get; set; }

        [Display(Name = "Certificate / licence number")]
        [StringLength(200, ErrorMessage = "At most 200 characters.")]
        public string? Reference { get; set; }

        /// <summary>"Change jurisdiction" (transfer): the new value per level code (the master's item id), from the dialog.</summary>
        public Dictionary<string, string> TransferValues { get; set; } = new();

        /// <summary>When the officer picks the transfer's approver.</summary>
        [Display(Name = "Approver")]
        public string? TransferApproverId { get; set; }

        /// <summary>Fields the applicant may correct (empty: the whole form).</summary>
        public List<string> ReturnedFields { get; set; } = new();

        /// <summary>Document attached with the action when the action asks for one (PDF or image, at most 10 MB).</summary>
        public IFormFile? Document { get; set; }

        /// <summary>
        /// Answers of the step's form (e.g. inspection report) as JSON, added to the post by workflow-actions.js from the
        /// form on the page when the action asks for it.
        /// </summary>
        public string? StageFormData { get; set; }

        // ------------------------------------------------------------------ shown by the form (filled on the server)

        public string Title { get; set; } = string.Empty;
        public string Kind { get; set; } = string.Empty;
        public string? ConfirmMessage { get; set; }
        public bool RemarksRequired { get; set; }
        public bool PickFields { get; set; }
        public List<WorkflowOptionDto> StepOptions { get; set; } = new();
        public List<WorkflowOptionDto> OfficerOptions { get; set; } = new();
        public List<WorkflowOptionDto> FieldOptions { get; set; } = new();

        /// <summary>"Change jurisdiction" (transfer): one dropdown per level it may change.</summary>
        public bool IsTransfer { get; set; }

        /// <summary>"Change jurisdiction" (transfer): the levels it may change (not posted).</summary>
        public List<WorkflowTransferLevelDto> TransferLevels { get; set; } = new();

        /// <summary>none | role | user | chosen (not posted).</summary>
        public string? ApprovalMode { get; set; }

        /// <summary>When the officer picks the approver: who may approve (not posted).</summary>
        public List<WorkflowOptionDto> ApproverOptions { get; set; } = new();

        /// <summary>Picking who acts next: optional | required, else hidden (not posted).</summary>
        public string NextOfficerMode { get; set; } = "hidden";

        /// <summary>The one-time code the officer received for this action (when the button asks for one).</summary>
        [Display(Name = "One-time code")]
        [StringLength(20)]
        public string? Otp { get; set; }

        /// <summary>Remarks, when given, need at least this many characters (not posted).</summary>
        public int? RemarksMinLength { get; set; }

        /// <summary>The button asks for a one-time code: its length, characters and minutes (not posted).</summary>
        public WorkflowActionOtpDto? OtpSettings { get; set; }

        /// <summary>The button books an officer's time (from the panel; not posted).</summary>
        public WorkflowAppointmentSettingsDto? Appointment { get; set; }

        /// <summary>The step the officer is picked for (wired buttons; send to step: the chosen one) (not posted).</summary>
        public string? NextStepName { get; set; }

        /// <summary>The officers of that step (wired buttons; send to step loads them when a step is chosen) (not posted).</summary>
        public List<WorkflowOptionDto> NextOfficerOptions { get; set; } = new();

        /// <summary>The action's own form / submit / API addresses, if a developer set them (not posted).</summary>
        public WorkflowCustomHandlingDto? Custom { get; set; }

        /// <summary>hidden | optional | required (filled from the action, not posted).</summary>
        public string RemarksMode { get; set; } = "optional";

        /// <summary>hidden | optional | required (filled from the action, not posted).</summary>
        public string DocumentMode { get; set; } = "hidden";
        public string? DocumentLabel { get; set; }

        /// <summary>
        /// The saved report offered above the upload box, to download, sign and upload back: its history entry and title
        /// (filled from the action, not posted). Not printable: its form's print settings turn Download PDF off.
        /// </summary>
        public long? DocumentReportEntryId { get; set; }
        public string? DocumentReportTitle { get; set; }
        public bool DocumentReportPrintable { get; set; }

        /// <summary>hidden | optional | required: a report form is saved with this action (filled from the action, not posted).</summary>
        public string StageFormMode { get; set; } = "hidden";

        /// <summary>The action's own report form, rendered in the dialog by workflow-actions.js (null: the step's form on the page).</summary>
        public string? ActionFormId { get; set; }
        public string? ActionFormTitle { get; set; }
    }

    /// <summary>Pulling an application from the pool (one click, no dialog).</summary>
    public class WorkflowPullRequestDto
    {
        [Required]
        public Guid? TaskId { get; set; }

        [Required, StringLength(100)]
        public string ActionKey { get; set; } = string.Empty;

        [StringLength(100)]
        public string? IdempotencyKey { get; set; }
    }

    /// <summary>Reports an event (payment received, report uploaded…) for a Wait for Event step.</summary>
    public class WorkflowEventSignalDto
    {
        [Required, StringLength(100)]
        public string SubjectId { get; set; } = string.Empty;

        [Required, StringLength(100)]
        public string EventKey { get; set; } = string.Empty;

        [StringLength(200)]
        public string? Reference { get; set; }

        [StringLength(2000)]
        public string? Remarks { get; set; }
    }
}
