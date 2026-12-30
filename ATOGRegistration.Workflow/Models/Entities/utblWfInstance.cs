using ATOGRegistration.Workflow.Models.Enums;

namespace ATOGRegistration.Workflow.Models.Entities
{
    /// <summary>One application's journey through a pinned workflow definition version.</summary>
    public class utblWfInstance
    {
        public Guid Id { get; set; } = Guid.NewGuid();
        public Guid ServiceId { get; set; }
        public Guid DefinitionId { get; set; }

        /// <summary>Host record id (e.g. utblFormBuilderApplication.Id).</summary>
        public string SubjectId { get; set; } = string.Empty;

        /// <summary>Human-readable host number (e.g. application number), denormalized for lists.</summary>
        public string? SubjectNumber { get; set; }

        public string ApplicantUserId { get; set; } = string.Empty;
        public WfApplicantType ApplicantType { get; set; } = WfApplicantType.Official;

        public long? DistrictID { get; set; }
        public long? BlockID { get; set; }
        public long? GPUID { get; set; }

        public string CurrentNodeId { get; set; } = string.Empty;
        public string? CurrentNodeName { get; set; }
        public WfStatus Status { get; set; } = WfStatus.Submitted;

        /// <summary>
        /// Status shown to users (utblWfStatuses): the custom status set by the current step or action when it fits
        /// <see cref="Status"/> and this service, otherwise the built-in entry for <see cref="Status"/>.
        /// </summary>
        public int? StatusId { get; set; }

        /// <summary>Stays true once final approval is given, even while payment or generation is pending.</summary>
        public bool IsApproved { get; set; }
        public DateTime? ApprovedOn { get; set; }
        public string? ApprovedById { get; set; }

        /// <summary>Workflow variables and the return stack used for "Return to Sender".</summary>
        public string? StateJson { get; set; }

        public string StartedById { get; set; } = string.Empty;
        public DateTime StartedOn { get; set; } = DateTime.UtcNow;
        public DateTime? CompletedOn { get; set; }
        public DateTime? LastActionOn { get; set; }

        public byte[] RowVersion { get; set; } = Array.Empty<byte>();

        public virtual utblWfService Service { get; set; } = null!;
        public virtual utblWfDefinition Definition { get; set; } = null!;
        public virtual ICollection<utblWfTask> Tasks { get; set; } = new List<utblWfTask>();
        public virtual ICollection<utblWfAuditLog> AuditLogs { get; set; } = new List<utblWfAuditLog>();
    }
}
