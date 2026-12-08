using ATOGRegistration.Workflow.Models.Enums;

namespace ATOGRegistration.Workflow.Models.Entities
{
    /// <summary>Append-only history of every workflow event; drives the timeline and reports.</summary>
    public class utblWfAuditLog
    {
        public long Id { get; set; }
        public Guid InstanceId { get; set; }
        public Guid? TaskId { get; set; }

        /// <summary>Started, Action, Claimed, Transferred, Escalated, Migrated, AdminMoved, ...</summary>
        public string EventType { get; set; } = string.Empty;

        public string? FromNodeId { get; set; }
        public string? ToNodeId { get; set; }
        public string? ActionKey { get; set; }
        public string? ActionLabel { get; set; }
        public WfStatus? StatusAfter { get; set; }

        public string? ActorId { get; set; }
        public string? ActorName { get; set; }
        public WfActorType ActorType { get; set; } = WfActorType.Official;

        public string? Remarks { get; set; }
        public string? IPAddress { get; set; }
        public string? DataJson { get; set; }
        public DateTime PerformedOn { get; set; } = DateTime.UtcNow;

        public virtual utblWfInstance Instance { get; set; } = null!;
    }
}
