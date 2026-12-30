namespace ATOGRegistration.Domain.Entities
{
    /// <summary>
    /// A status shown to users. Built-in rows (IsSystem) mirror <see cref="Enums.ApplicationStatus"/> (StatusID = enum
    /// value); custom rows belong to one built-in Category, so logic that checks the built-in status keeps working.
    /// </summary>
    public class utblMstApplicationStatus
    {
        public int StatusID { get; set; }
        public string Name { get; set; } = string.Empty;

        /// <summary>The built-in status (ApplicationStatus value) this status is a variant of.</summary>
        public int Category { get; set; }

        /// <summary>Badge colour key: secondary, primary, info, success, warning, danger, dark, purple.</summary>
        public string Color { get; set; } = "secondary";
        public int SortOrder { get; set; }
        public bool IsSystem { get; set; }
        public bool IsActive { get; set; } = true;
        public string? CreatedById { get; set; }
        public DateTime CreatedOn { get; set; } = DateTime.UtcNow;
        public string? LastModifiedById { get; set; }
        public DateTime? LastModifiedOn { get; set; }
    }
}
