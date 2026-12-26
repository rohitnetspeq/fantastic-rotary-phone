using System.ComponentModel.DataAnnotations;

namespace ATOGRegistration.Application.DTOs
{
    // Forms of the workflow admin dialogs (Admin → Workflows, Statuses, Users and roles). Static rules here
    // (unobtrusive on the client, ModelState on the server); rules needing data (code taken, workflow exists, valid
    // routing JSON…) are checked by the workflow API and shown in the form's summary.

    /// <summary>New workflow dialog.</summary>
    public class WorkflowCreateFormDto
    {
        [Display(Name = "Name")]
        [Required(ErrorMessage = "Enter the workflow name.")]
        [StringLength(200, ErrorMessage = "At most 200 characters.")]
        public string Name { get; set; } = string.Empty;

        [Display(Name = "Code")]
        [Required(ErrorMessage = "Enter the workflow code.")]
        [RegularExpression("^[A-Za-z0-9_-]{2,50}$", ErrorMessage = "Use 2-50 letters, digits, '-' or '_'.")]
        public string Code { get; set; } = string.Empty;

        [Display(Name = "Description")]
        [StringLength(1000, ErrorMessage = "At most 1000 characters.")]
        public string? Description { get; set; }
    }

    /// <summary>Application type dialog (service ↔ form ↔ workflow, with districts that follow another workflow).</summary>
    public class WorkflowServiceFormDto
    {
        public Guid? Id { get; set; }

        [Display(Name = "Name")]
        [Required(ErrorMessage = "Enter the name.")]
        [StringLength(200, ErrorMessage = "At most 200 characters.")]
        public string Name { get; set; } = string.Empty;

        [Display(Name = "Code")]
        [Required(ErrorMessage = "Enter the code.")]
        [RegularExpression("^[A-Za-z0-9_-]{2,50}$", ErrorMessage = "Use 2-50 letters, digits, '-' or '_'.")]
        public string Code { get; set; } = string.Empty;

        [Display(Name = "Form")]
        public string? FormId { get; set; }

        [Display(Name = "Workflow")]
        [Required(ErrorMessage = "Select the workflow.")]
        public string WorkflowCode { get; set; } = string.Empty;

        /// <summary>1 official, 2 citizen, 3 both.</summary>
        [Display(Name = "Who applies")]
        [Range(1, 3, ErrorMessage = "Choose who applies.")]
        public int ApplicantType { get; set; } = 1;

        [Display(Name = "Use workflow engine for new submissions")]
        public bool UseWorkflowEngine { get; set; }

        [Display(Name = "Active")]
        public bool IsActive { get; set; } = true;

        [Display(Name = "Routing map")]
        [StringLength(2000, ErrorMessage = "At most 2000 characters.")]
        public string? RoutingMapJson { get; set; }

        [Display(Name = "Description")]
        [StringLength(1000, ErrorMessage = "At most 1000 characters.")]
        public string? Description { get; set; }

        /// <summary>Districts that follow another workflow than <see cref="WorkflowCode"/>.</summary>
        public List<WorkflowDistrictRowDto> DistrictWorkflows { get; set; } = new();

        /// <summary>
        /// keep | switch: when "Change jurisdiction" moves an application to a district with another workflow, it stays
        /// in its current workflow (keep, the default) or moves to the new district's (switch).
        /// </summary>
        [Display(Name = "When the district changes")]
        [RegularExpression("^(keep|switch)$", ErrorMessage = "Choose keep or switch.")]
        public string? OnJurisdictionChange { get; set; }

        /// <summary>
        /// Jurisdiction values applicants may choose, at any level (e.g. location codes); a level with none ticked offers
        /// every active value. Saved separately.
        /// </summary>
        public List<long> OfferedValueIds { get; set; } = new();
    }

    public class WorkflowDistrictRowDto
    {
        [Display(Name = "District")]
        [Required(ErrorMessage = "Choose the district.")]
        [Range(1, long.MaxValue, ErrorMessage = "Choose the district.")]
        public long? DistrictID { get; set; }

        [Display(Name = "Workflow")]
        [Required(ErrorMessage = "Choose the workflow.")]
        public string WorkflowCode { get; set; } = string.Empty;

        /// <summary>keep | switch for applications on this workflow moved to another district; empty = as above.</summary>
        [RegularExpression("^(keep|switch)$", ErrorMessage = "Choose keep or switch.")]
        public string? OnJurisdictionChange { get; set; }
    }

    /// <summary>
    /// A jurisdiction level as the application type dialog lists it for "Values offered"
    /// (api/workflow/jurisdictions/services/{id}/offered).
    /// </summary>
    public class WorkflowOfferedLevelOption
    {
        public string Code { get; set; } = string.Empty;

        /// <summary>The level with the levels above it, e.g. "District › Office › Location code".</summary>
        public string Path { get; set; } = string.Empty;
        public List<WorkflowOfferedValueOption> Values { get; set; } = new();
    }

    public class WorkflowOfferedValueOption
    {
        public long Id { get; set; }

        /// <summary>The value with the values above it.</summary>
        public string Path { get; set; } = string.Empty;
        public bool IsActive { get; set; }
        public bool Offered { get; set; }
    }

    /// <summary>The offered values response (api/workflow/jurisdictions/services/{id}/offered).</summary>
    public class WorkflowOfferedValuesOption
    {
        public List<WorkflowOfferedLevelOption> Levels { get; set; } = new();
    }

    /// <summary>Status dialog (built-in statuses: only name, colour and order change).</summary>
    public class WorkflowStatusFormDto
    {
        public int? Id { get; set; }
        public bool IsSystem { get; set; }

        [Display(Name = "Application type")]
        public Guid? ServiceId { get; set; }

        [Display(Name = "Name")]
        [Required(ErrorMessage = "Enter the status name.")]
        [StringLength(100, ErrorMessage = "At most 100 characters.")]
        public string Name { get; set; } = string.Empty;

        /// <summary>The workflow status (number) this one is shown for.</summary>
        [Display(Name = "Shown for")]
        [Range(1, 255, ErrorMessage = "Choose the workflow status.")]
        public int Category { get; set; } = 2;

        [Display(Name = "Colour")]
        [Required(ErrorMessage = "Choose the colour.")]
        [StringLength(20)]
        public string Color { get; set; } = "secondary";

        [Display(Name = "Order")]
        [Range(0, 100000, ErrorMessage = "0 to 100000.")]
        public int SortOrder { get; set; } = 200;

        [Display(Name = "Active")]
        public bool IsActive { get; set; } = true;
    }

    /// <summary>User kept by the workflow (local directory).</summary>
    public class WorkflowUserFormDto
    {
        /// <summary>False when editing: the user id cannot change.</summary>
        public bool IsNew { get; set; } = true;

        [Display(Name = "User id")]
        [Required(ErrorMessage = "Enter the user id.")]
        [StringLength(450, ErrorMessage = "At most 450 characters.")]
        public string UserId { get; set; } = string.Empty;

        [Display(Name = "Name")]
        [Required(ErrorMessage = "Enter the name.")]
        [StringLength(200, ErrorMessage = "At most 200 characters.")]
        public string DisplayName { get; set; } = string.Empty;

        [Display(Name = "E-mail")]
        [EmailAddress(ErrorMessage = "Enter a valid e-mail address.")]
        [StringLength(256, ErrorMessage = "At most 256 characters.")]
        public string? Email { get; set; }

        [Display(Name = "Mobile")]
        [RegularExpression(@"^\+?[0-9 -]{7,20}$", ErrorMessage = "Enter a valid mobile number.")]
        public string? Mobile { get; set; }

        [Display(Name = "Active")]
        public bool IsActive { get; set; } = true;
    }

    /// <summary>Role kept by the workflow (local directory).</summary>
    public class WorkflowRoleFormDto
    {
        public int? Id { get; set; }

        [Display(Name = "Name")]
        [Required(ErrorMessage = "Enter the role name.")]
        [StringLength(256, ErrorMessage = "At most 256 characters.")]
        public string Name { get; set; } = string.Empty;

        [Display(Name = "Description")]
        [StringLength(500, ErrorMessage = "At most 500 characters.")]
        public string? Description { get; set; }

        [Display(Name = "Active")]
        public bool IsActive { get; set; } = true;
    }

    /// <summary>A choice in a dialog's drop-down (forms, workflows, districts, services, workflow statuses).</summary>
    public class WorkflowOptionDto
    {
        public string Value { get; set; } = string.Empty;
        public string Text { get; set; } = string.Empty;
    }
}
