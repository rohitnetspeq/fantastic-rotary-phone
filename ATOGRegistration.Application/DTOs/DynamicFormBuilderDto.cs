using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace ATOGRegistration.Application.DTOs
{
    #region Form Defination DTO
    public class FormDefinitionDto
    {
        public string? Id { get; set; }

        [Required(ErrorMessage = "Form name is required")]
        public string Name { get; set; } = string.Empty;

        public string Description { get; set; } = string.Empty;
        public string Category { get; set; } = string.Empty;
        public int Version { get; set; } = 1;
        public string Status { get; set; } = "Draft"; // Draft, Published, Archived
        /// <summary>
        /// Complete SurveyJS survey JSON schema including pages, panels, elements, logic, etc.
        /// </summary>
        [Required(ErrorMessage = "Form schema is required")]
        public string SchemaJson { get; set; } = string.Empty;

        public DateTime? CreatedOn { get; set; }
        public string? CreatedBy { get; set; }
        public DateTime? LastModifiedOn { get; set; }
        public string? LastModifiedBy { get; set; }
        public DateTime? PublishedOn { get; set; }
    }
    public class CreateFormDefinitionDto
    {
        [Required(ErrorMessage = "Form name is required")]
        public string Name { get; set; } = string.Empty;

        public string Description { get; set; } = string.Empty;
        public string Category { get; set; } = string.Empty;

        /// <summary>
        /// Complete SurveyJS survey JSON schema
        /// </summary>
        [Required(ErrorMessage = "Form schema is required")]
        public string SchemaJson { get; set; } = string.Empty;
    }

    /// <summary>
    /// Update form definition - all fields optional
    /// UpdateAsync handles: metadata updates, schema updates, versioning, and publishing
    /// </summary>
    public class UpdateFormDefinitionDto
    {
        public string? Name { get; set; }
        public string? Description { get; set; }
        public string? Category { get; set; }
        public string? Status { get; set; }

        /// <summary>
        /// Complete SurveyJS survey JSON schema
        /// </summary>
        public string? SchemaJson { get; set; }
    }

    public class FormVersionDto
    {
        public string Id { get; set; } = string.Empty;
        public string FormDefinitionId { get; set; } = string.Empty;
        public int VersionNumber { get; set; }
        public string SchemaJson { get; set; } = string.Empty;
        public string ChangeLog { get; set; } = string.Empty;
        public string CreatedById { get; set; } = string.Empty;
        public string? CreatedBy { get; set; }
        public DateTime CreatedOn { get; set; }
    }

    public class CreateVersionDto
    {
        public string ChangeLog { get; set; } = string.Empty;
    }

    public class VersionComparisonDto
    {
        public FormVersionDto Version1 { get; set; } = null!;
        public FormVersionDto Version2 { get; set; } = null!;
        public List<FieldChange> Changes { get; set; } = new();
    }
    public class FieldChange
    {
        public string FieldName { get; set; } = string.Empty;
        public string ChangeType { get; set; } = string.Empty; // Added, Removed, Modified
        public string? OldValue { get; set; }
        public string? NewValue { get; set; }
    }
    public class SaveSchemaDto
    {
        public string SchemaJson { get; set; } = string.Empty;
    }
    public class UpdateStatusRequest
    {
        public string Status { get; set; } = string.Empty;
    }

    public class FormListItem
    {
        public string Id { get; set; } = string.Empty;
        public string Name { get; set; } = string.Empty;
        public string Description { get; set; } = string.Empty;
        public int Version { get; set; } = 1;
    }
    #endregion

    #region Form Submission DTO
    public class FormSubmissionDto
    {
        public string? Id { get; set; }
        public string FormDefinitionId { get; set; } = string.Empty;
        public string? ApplicationId { get; set; } // Links to Application aggregate
        public string SubmittedData { get; set; } = string.Empty; // JSON data
        public string Status { get; set; } = "Draft"; // Draft, Submitted, Approved, Rejected
        public int? CurrentStep { get; set; } // For multi-step forms
        public bool IsFinalSubmission { get; set; } = false;
        public DateTime? SubmittedOn { get; set; }
        public string? SubmittedBy { get; set; }
    }
    public class FormEditDto
    {
        public string FormDefinitionId { get; set; } = string.Empty;
        public string ApplicationId { get; set; } = string.Empty;
        //public string ApplicationFormId { get; set; } = string.Empty;
        public string SubmissionId { get; set; } = string.Empty;
        public string Name { get; set; } = string.Empty;
        public string? Description { get; set; }
        public string SchemaJson { get; set; } = string.Empty;
        public string DataJson { get; set; } = string.Empty;
        //public long? SurveyID { get; set; }
        //public ApplicationStatus Status { get; set; }
        public int Status { get; set; }
        public string StatusName { get; set; } = string.Empty;

        /// <summary>Status master name and badge colour (custom status when the workflow set one).</summary>
        public string StatusDisplayName { get; set; } = string.Empty;
        public string StatusColor { get; set; } = "secondary";
        //public ApplicationStatus Status { get; set; } = ApplicationStatus.Draft;
        // Null for forms that do not fill the applicant's name, district, block or GPU (e.g. TA/TO registration):
        // these columns must stay nullable or reading the row throws and the form cannot be opened
        public string? Beneficiary { get; set; }
        [NotMapped]
        public string? ApplicantName { get; set; }
        public string? DistrictName { get; set; }
        public string? BlockName { get; set; }
        public string? GPUName { get; set; }
        public string? SurveyName { get; set; }
        public string? ApplicationNumber { get; set; }

        /// <summary>The licence / certificate issued for it, as on the applications list (not a column of the procedure).</summary>
        public ApplicationLicenceInfoDto? Licence { get; set; }

        /// <summary>The other documents issued for it that the user may download (ID card, permit…).</summary>
        public List<ApplicationDocumentInfoDto> Documents { get; set; } = new();

        /// <summary>How the form prints (Download PDF / Print); not a column of the procedure.</summary>
        public FormPrintSettingsDto Print { get; set; } = new();
    }
    public class SubmitFormDto
    {
        public string FormDefinitionId { get; set; } = string.Empty;
        public string? ApplicationId { get; set; }
        public Dictionary<string, object> FormData { get; set; } = new();
        //public int? StepNumber { get; set; } // For multi-step partial submissions
        public bool IsFinalSubmit { get; set; } = false;
        public bool SaveAsDraft { get; set; } = false;

        /// <summary>
        /// With SaveAsDraft: the applicant finished the form and goes to pay the fee collected at submission, so the
        /// answers are checked and the application becomes Payment pending (not a draft) until it is submitted.
        /// </summary>
        public bool AwaitingPayment { get; set; }
    }
    public class UpdateFormDto
    {
        public string SubmissionId { get; set; } = string.Empty;
        public string FormDefinitionId { get; set; } = string.Empty;
        public string? ApplicationId { get; set; }
        public Dictionary<string, object> FormData { get; set; } = new();
        //public JsonElement FormData { get; set; }
        //public int? StepNumber { get; set; } // For multi-step partial submissions
        public bool IsFinalSubmit { get; set; } = false;
        public bool IsConverted { get; set; } = false;

        /// <summary>
        /// Set when the page was opened by an "open page" workflow action (?wfAction=key). The application keeps its
        /// status and the action is recorded in the workflow history once the form is saved.
        /// </summary>
        public string? WorkflowActionKey { get; set; }

        /// <summary>
        /// Only saves the answers and keeps the application's status (draft or returned): used before paying a fee
        /// stage whose payment submits the application.
        /// </summary>
        public bool SaveOnly { get; set; }

        /// <summary>
        /// With SaveOnly on a draft: the applicant finished the form and goes to pay the fee collected at submission,
        /// so the answers are checked and the application becomes Payment pending until it is submitted.
        /// </summary>
        public bool AwaitingPayment { get; set; }
    }
    #endregion
    #region Form Application Submit DTO
    public class ApplicationFormDto
    {
        public string Id { get; set; } = string.Empty;
        public string ApplicationId { get; set; } = string.Empty;
        public string FormDefinitionId { get; set; } = string.Empty;
        public string FormName { get; set; } = string.Empty;
        public int Order { get; set; }
        public string Mode { get; set; } = "initial"; // initial, dependent, final
        public string Status { get; set; } = string.Empty;
        public bool CreatesApplication { get; set; } = false;
        public bool IsFinalSubmit { get; set; } = false;
        public string? EnabledAfter { get; set; } // FormId that must be completed first
        public bool IsCompleted { get; set; } = false;
        public DateTime? CompletedOn { get; set; }
        public DateTime? SubmittedOn { get; set; }
        public string? SubmissionId { get; set; }
    }
    public class ApplicationDto
    {
        public string Id { get; set; } = string.Empty;
        public string ApplicationNumber { get; set; } = string.Empty;
        public string ApplicationType { get; set; } = string.Empty;
        public string Status { get; set; } = string.Empty;
        public DateTime CreatedOn { get; set; }
        public string CreatedBy { get; set; } = string.Empty;
        public DateTime? SubmittedOn { get; set; }
        public DateTime? SubmittedDate { get; set; }
        public DateTime? CompletedOn { get; set; }
        public DateTime? CompletedDate { get; set; }
        public string? FormName { get; set; }
        public string? CurrentStepName { get; set; }
        public string? SubmissionData { get; set; }
        public string? AssignedTo { get; set; }
        public string? Department { get; set; }
        public Dictionary<string, object> Metadata { get; set; } = new();
        public List<ApplicationFormDto> Forms { get; set; } = new();
    }

    public class ApplicationListItemDto
    {
        public string Id { get; set; } = string.Empty;
        public string FormDefinitionId { get; set; } = string.Empty;
        // List-only fields read from the form and its configured answer mapping, not legacy SP columns.
        [System.ComponentModel.DataAnnotations.Schema.NotMapped]
        public string? FormName { get; set; }
        [System.ComponentModel.DataAnnotations.Schema.NotMapped]
        public string? GenderName { get; set; }
        [System.ComponentModel.DataAnnotations.Schema.NotMapped]
        public DateTime? DateOfBirth { get; set; }
        [System.ComponentModel.DataAnnotations.Schema.NotMapped]
        public string? ContactNumber { get; set; }
        public string ApplicationNumber { get; set; } = string.Empty;
        public string ApplicationType { get; set; } = string.Empty;
        public int? StatusID { get; set; }
        public string Status { get; set; } = string.Empty;

        /// <summary>Status master badge colour for <see cref="Status"/>.</summary>
        public string StatusColor { get; set; } = "secondary";

        /// <summary>Where an unpaid fee stands, e.g. "Payment failed: retry" or "Bank receipt awaiting verification".</summary>
        public string? PaymentNote { get; set; }

        /// <summary>Badge colour of <see cref="PaymentNote"/>.</summary>
        public string? PaymentNoteColor { get; set; }
        public string Name { get; set; } = string.Empty;
        public long? DistrictID { get; set; }
        public string? DistrictName { get; set; }
        public long? BlockID { get; set; }
        public string? BlockName { get; set; }
        public long? GPUID { get; set; }
        public string? GPUName { get; set; }
        public long? SurveyID { get; set; }
        public string? SurveyName { get; set; }
        public int? Age { get; set; }
        public string? Gender { get; set; } = string.Empty;
        public DateTime CreatedOn { get; set; }

        /// <summary>When it was first submitted (null for drafts); CreatedOn is when it was started.</summary>
        public DateTime? SubmittedOn { get; set; }
        public string CreatedBy { get; set; } = string.Empty;
        public DateTime? LastModifiedOn { get; set; }
        public string? LastModifiedBy { get; set; } = string.Empty;
        public int TotalForms { get; set; }
        public int CompletedForms { get; set; }

        /// <summary>Set when the application is workflow-managed (not a column of the list procedure).</summary>
        public ApplicationWorkflowInfoDto? Workflow { get; set; }

        /// <summary>The licence / certificate issued for it, or the one it renews (Renew button).</summary>
        public ApplicationLicenceInfoDto? Licence { get; set; }

        /// <summary>The other documents issued for it that the user may download (ID card, permit…).</summary>
        public List<ApplicationDocumentInfoDto> Documents { get; set; } = new();
    }
    public class AssignApplicationDto
    {
        public string AssignedToId { get; set; } = string.Empty;
    }
    public class CreateApplicationDto
    {
        [Required(ErrorMessage = "Application type is required")]
        public string ApplicationType { get; set; } = string.Empty;
        public string? FormDefinitionId { get; set; }
        public Guid ApplicantUserId { get; set; }
        //public string? DepartmentId { get; set; }
        public Dictionary<string, object> Metadata { get; set; } = new();
        public Dictionary<string, object> FormData { get; set; } = new();
    }

    public class UpdateApplicationDto
    {
        public string? AssignedToId { get; set; }
        //public string? DepartmentId { get; set; }
        public Dictionary<string, object> Metadata { get; set; } = new();
    }

    public class SubmitApplicationDto
    {
        public string ApplicationId { get; set; } = string.Empty;
        public List<string> RequiredFormIds { get; set; } = new(); // All forms that must be completed
    }
    #endregion

    #region File Attachment DTO
    public class FileAttachmentDto
    {
        public string Id { get; set; } = string.Empty;
        public string FormSubmissionId { get; set; } = string.Empty;
        public string ApplicationId { get; set; } = string.Empty;
        public string FieldName { get; set; } = string.Empty;
        public string OriginalFileName { get; set; } = string.Empty;
        public string FileUrl { get; set; } = string.Empty;
        public string ContentType { get; set; } = string.Empty;
        public long FileSizeBytes { get; set; }
        public string FileSizeFormatted { get; set; } = string.Empty;
        public DateTime UploadedOn { get; set; }
        public string UploadedByName { get; set; } = string.Empty;
    }
    public class CreateFileAttachmentDto
    {
        public string FormSubmissionId { get; set; } = string.Empty;
        public string ApplicationId { get; set; } = string.Empty;
        public string FieldName { get; set; } = string.Empty;
        public string OriginalFileName { get; set; } = string.Empty;
        public string StoredFileName { get; set; } = string.Empty;
        public string FilePath { get; set; } = string.Empty;
        public string FileUrl { get; set; } = string.Empty;
        public string ContentType { get; set; } = string.Empty;
        public long FileSizeBytes { get; set; }
    }
    public class FileUploadResponseDto
    {
        public string FileUrl { get; set; } = string.Empty;
        public string FilePath { get; set; } = string.Empty;
        public string FileName { get; set; } = string.Empty;
        public string FileId { get; set; } = string.Empty;
        public long FileSizeBytes { get; set; }
    }
    public class DeleteFileDto
    {
        public string FileId { get; set; } = string.Empty;
        public string FilePath { get; set; } = string.Empty;
    }
    public class Base64FileUploadDto
    {
        public string Base64Content { get; set; } = string.Empty;
        public string FileName { get; set; } = string.Empty;
        public string? Folder { get; set; }
        public string? SubmissionId { get; set; }
        public string? ApplicationId { get; set; }
        public string? FieldName { get; set; }
    }

    #endregion

    #region Server Side Validation
    public class FormValidationErrorDto
    {
        public string FieldName { get; set; } = string.Empty;
        public string FieldTitle { get; set; } = string.Empty;
        public string Message { get; set; } = string.Empty;
    }
    #endregion
    #region Action Workflow DTO
    public class ApplicationActionRequestDto
    {
        public string SubmissionId { get; set; } = string.Empty;
        public string ApplicationId { get; set; } = string.Empty;
        public string Action { get; set; } = string.Empty;
        public string Remarks { get; set; } = string.Empty;
    }

    public class ApplicationMarkDeadDto
    {
        [Required]
        public string ApplicationId { get; set; } = default!;
        [Required]
        public bool IsDead { get; set; }
    }
    #endregion
}
