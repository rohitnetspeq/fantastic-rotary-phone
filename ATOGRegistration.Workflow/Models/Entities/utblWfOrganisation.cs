namespace ATOGRegistration.Workflow.Models.Entities
{
    /// <summary>
    /// A department, section, wing or office of the client organisation. Units form a tree (a section belongs to a
    /// department). A read-only copy of the master lists (Admin → Masters → Master lists, see
    /// <see cref="WorkflowOrganisationOptions"/>), kept so steps and postings keep their ids.
    /// </summary>
    public class utblWfOrgUnit
    {
        public int Id { get; set; }

        /// <summary>The master list it is copied from (e.g. "section"); null for a unit not linked yet.</summary>
        public string? MasterCode { get; set; }

        /// <summary>The master item's id; the sync matches on it (or, the first time, on the code).</summary>
        public string? MasterItemId { get; set; }

        /// <summary>Short stable key used in conditions (applicant.unit), e.g. "ACCOUNTS".</summary>
        public string Code { get; set; } = string.Empty;
        public string Name { get; set; } = string.Empty;

        /// <summary>What this level is called, e.g. Department, Section, Wing (display only).</summary>
        public string? Kind { get; set; }

        public int? ParentId { get; set; }
        public int SortOrder { get; set; }
        public bool IsActive { get; set; } = true;
        public DateTime CreatedOn { get; set; } = DateTime.UtcNow;

        public virtual utblWfOrgUnit? Parent { get; set; }
    }

    /// <summary>
    /// A designation (post), e.g. Under Secretary. Level orders them (higher = more senior) for conditions. A read-only
    /// copy of the designation master list.
    /// </summary>
    public class utblWfDesignation
    {
        public int Id { get; set; }

        /// <summary>The master item's id; the sync matches on it (or, the first time, on the code).</summary>
        public string? MasterItemId { get; set; }

        /// <summary>Short stable key used in conditions (applicant.designation), e.g. "US".</summary>
        public string Code { get; set; } = string.Empty;
        public string Name { get; set; } = string.Empty;

        /// <summary>Optional seniority, e.g. 1 = Assistant … 10 = Principal Director (applicant.designationLevel).</summary>
        public int? Level { get; set; }

        public int SortOrder { get; set; }
        public bool IsActive { get; set; } = true;
        public DateTime CreatedOn { get; set; } = DateTime.UtcNow;
    }

    /// <summary>
    /// Where a user works in the organisation: a unit and/or a designation (both optional). A user may have several
    /// (e.g. holds charge of two sections); one is primary, which conditions on the applicant read.
    /// </summary>
    public class utblWfUserPosting
    {
        public long Id { get; set; }
        public string UserId { get; set; } = string.Empty;
        public int? OrgUnitId { get; set; }
        public int? DesignationId { get; set; }
        public bool IsPrimary { get; set; }
        public string? CreatedById { get; set; }
        public DateTime CreatedOn { get; set; } = DateTime.UtcNow;

        public virtual utblWfOrgUnit? OrgUnit { get; set; }
        public virtual utblWfDesignation? Designation { get; set; }
    }
}
