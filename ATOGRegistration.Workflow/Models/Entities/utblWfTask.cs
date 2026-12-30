using ATOGRegistration.Workflow.Models.Enums;

namespace ATOGRegistration.Workflow.Models.Entities
{
    /// <summary>A unit of work waiting on a person: officer review, applicant correction, payment, generation or consult.</summary>
    public class utblWfTask
    {
        public Guid Id { get; set; } = Guid.NewGuid();
        public Guid InstanceId { get; set; }
        public string NodeId { get; set; } = string.Empty;
        public string? NodeName { get; set; }
        public WfTaskType TaskType { get; set; } = WfTaskType.Official;
        public WfTaskStatus Status { get; set; } = WfTaskStatus.Pending;

        // Assignment: resolved snapshot of the step rule, used to build inboxes
        public string? AssignedToId { get; set; }
        public string? AssignedRoles { get; set; }
        public string? AssignedPermission { get; set; }
        public WfZoneLevel ZoneLevel { get; set; } = WfZoneLevel.State;
        public long? DistrictID { get; set; }
        public long? BlockID { get; set; }
        public long? GPUID { get; set; }

        /// <summary>
        /// The jurisdiction level the step is assigned at (utblWfJurisdictionLevels; null: anyone with the role), the
        /// application's value at that level, and that value with every value above it ("|12|3|1|"): officers mapped to
        /// any of them (or to the whole state) may act.
        /// </summary>
        public int? JurisdictionLevelId { get; set; }
        public long? JurisdictionValueId { get; set; }
        public string? JurisdictionPath { get; set; }

        /// <summary>"|3|7|": units (departments/sections) the officer must be posted in; null = any.</summary>
        public string? AssignedOrgUnits { get; set; }

        /// <summary>"|2|": designations the officer must hold (in the same posting as the unit); null = any.</summary>
        public string? AssignedDesignations { get; set; }

        public string? ClaimedById { get; set; }
        public DateTime? ClaimedOn { get; set; }

        /// <summary>Set on consult (mark-to) tasks; points at the task waiting for the reply.</summary>
        public Guid? ParentTaskId { get; set; }

        public DateTime CreatedOn { get; set; } = DateTime.UtcNow;
        public DateTime? DueOn { get; set; }

        /// <summary>A Waiting Period's task: it moves on by itself when <see cref="ElapsesOn"/> has passed.</summary>
        public bool IsTimer { get; set; }

        /// <summary>When a Waiting Period ends (UTC); null while its start date is still empty.</summary>
        public DateTime? ElapsesOn { get; set; }

        /// <summary>Overdue reminders sent by the SLA monitor (the first one when the task becomes overdue).</summary>
        public int ReminderCount { get; set; }
        public DateTime? LastReminderOn { get; set; }
        public DateTime? CompletedOn { get; set; }
        public string? CompletedById { get; set; }

        // Outcome
        public string? ActionKey { get; set; }
        public string? TargetNodeId { get; set; }
        public string? Remarks { get; set; }
        public string? ReturnedFieldsJson { get; set; }

        /// <summary>Reference supplied by the host when completing payment/generation (payment ref, certificate no.).</summary>
        public string? ExternalRef { get; set; }

        public string? IdempotencyKey { get; set; }

        public byte[] RowVersion { get; set; } = Array.Empty<byte>();

        public virtual utblWfInstance Instance { get; set; } = null!;
        public virtual utblWfTask? ParentTask { get; set; }
    }
}
