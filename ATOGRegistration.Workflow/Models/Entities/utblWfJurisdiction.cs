using ATOGRegistration.Workflow.Models.Enums;

namespace ATOGRegistration.Workflow.Models.Entities
{
    /// <summary>
    /// A level of jurisdiction, e.g. District, Block, GPU, Office, Location, Division, Range, Beat. A level may sit under
    /// another (Block under District, Office under District, Beat under Range), so hierarchies share their upper levels.
    /// Steps assign "officers of the application's &lt;level&gt;"; officers are mapped to values of any level.
    /// </summary>
    public class utblWfJurisdictionLevel
    {
        public int Id { get; set; }

        /// <summary>Unique key, lowercase (e.g. "range"); conditions read jurisdiction.&lt;code&gt;.</summary>
        public string Code { get; set; } = string.Empty;
        public string Name { get; set; } = string.Empty;

        /// <summary>The level above (its values are the parents of this level's values); null: a top level.</summary>
        public int? ParentLevelId { get; set; }

        /// <summary>The zone level this level stands for in older workflows (District, Block, GPU); null for every other level.</summary>
        public WfZoneLevel? LegacyLevel { get; set; }

        /// <summary>
        /// The master list the values come from (IWorkflowMasterCatalog): the same list the forms' choices come from. Its
        /// items are copied here (read-only).
        /// </summary>
        public string MasterCode { get; set; } = string.Empty;

        public int SortOrder { get; set; }
        public bool IsActive { get; set; } = true;
        public DateTime CreatedOn { get; set; } = DateTime.UtcNow;

        public virtual utblWfJurisdictionLevel? ParentLevel { get; set; }
    }

    /// <summary>
    /// A value of a level, e.g. the Range "Gangtok" under the Division "East Territorial": a read-only copy of the master's
    /// item (synced), kept for officer mappings and applications' values.
    /// </summary>
    public class utblWfJurisdictionValue
    {
        public long Id { get; set; }
        public int LevelId { get; set; }

        /// <summary>The value above it (a value of the level's parent level); null for a top level.</summary>
        public long? ParentId { get; set; }

        /// <summary>Optional short code shown with the name, e.g. BAC/NMTG.</summary>
        public string? Code { get; set; }
        public string Name { get; set; } = string.Empty;

        /// <summary>
        /// The master item's id (e.g. the district id, a master list item's id); used to match form answers and earlier
        /// data. Unique per level.
        /// </summary>
        public string? ExternalId { get; set; }

        public int SortOrder { get; set; }
        public bool IsActive { get; set; } = true;
        public DateTime CreatedOn { get; set; } = DateTime.UtcNow;

        public virtual utblWfJurisdictionLevel Level { get; set; } = null!;
        public virtual utblWfJurisdictionValue? Parent { get; set; }
    }

    /// <summary>
    /// Where an officer works: a value of any level, covering every value under it (a District covers its Blocks, GPUs,
    /// Offices and Locations; a Division its Ranges and Beats). No value: the whole state (every value of every level).
    /// Kept by the workflow, so it works with every directory.
    /// </summary>
    public class utblWfUserJurisdiction
    {
        public long Id { get; set; }
        public string UserId { get; set; } = string.Empty;

        /// <summary>Null: the whole state.</summary>
        public long? ValueId { get; set; }
        public string? CreatedById { get; set; }
        public DateTime CreatedOn { get; set; } = DateTime.UtcNow;

        public virtual utblWfJurisdictionValue? Value { get; set; }
    }

    /// <summary>
    /// A value an application type offers its applicants at a level (e.g. the location codes a service is processed at).
    /// A type without rows at a level offers every active value of it; with rows, only these (and what leads to them).
    /// </summary>
    public class utblWfServiceOfferedValue
    {
        public long Id { get; set; }
        public Guid ServiceId { get; set; }
        public long ValueId { get; set; }

        public virtual utblWfJurisdictionValue Value { get; set; } = null!;
    }

    /// <summary>An application's value of a level (from its form answers; changed by a transfer).</summary>
    public class utblWfInstanceJurisdiction
    {
        public long Id { get; set; }
        public Guid InstanceId { get; set; }
        public int LevelId { get; set; }
        public long ValueId { get; set; }

        public virtual utblWfJurisdictionValue Value { get; set; } = null!;
    }

    /// <summary>
    /// A jurisdiction transfer waiting for approval (the action's TransferApproval): what was asked, by whom, and who may
    /// approve it. Approving carries the transfer out; rejecting leaves the application where it is.
    /// </summary>
    public class utblWfTransferRequest
    {
        public Guid Id { get; set; } = Guid.NewGuid();
        public Guid InstanceId { get; set; }
        public Guid TaskId { get; set; }
        public string NodeId { get; set; } = string.Empty;
        public string ActionKey { get; set; } = string.Empty;
        public string ActionLabel { get; set; } = string.Empty;

        /// <summary>The new values asked for (level code → answer), as JSON.</summary>
        public string ValuesJson { get; set; } = "{}";

        /// <summary>Old → new per level, by name (FieldChange list), as JSON.</summary>
        public string ChangesJson { get; set; } = "[]";
        public string? Remarks { get; set; }

        public string RequestedById { get; set; } = string.Empty;
        public string RequestedByName { get; set; } = string.Empty;
        public DateTime RequestedOn { get; set; } = DateTime.UtcNow;

        /// <summary>role | user | chosen, with the roles, the user (user / chosen) and the level approvers must cover.</summary>
        public string ApproverMode { get; set; } = string.Empty;
        public string? ApproverRoles { get; set; }
        public string? ApproverUserId { get; set; }
        public int? ApproverLevelId { get; set; }

        /// <summary>Pending | Approved | Rejected | Cancelled (the application moved on before a decision).</summary>
        public string Status { get; set; } = "Pending";
        public string? DecidedById { get; set; }
        public DateTime? DecidedOn { get; set; }
        public string? DecisionRemarks { get; set; }
    }
}
