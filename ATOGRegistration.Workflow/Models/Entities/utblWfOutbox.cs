using ATOGRegistration.Workflow.Models.Enums;

namespace ATOGRegistration.Workflow.Models.Entities
{
    /// <summary>Side effects (notifications etc.) written in the action transaction and processed later with retry.</summary>
    public class utblWfOutbox
    {
        public long Id { get; set; }
        public Guid? InstanceId { get; set; }
        public string EventType { get; set; } = string.Empty;
        public string PayloadJson { get; set; } = string.Empty;
        public WfOutboxStatus Status { get; set; } = WfOutboxStatus.Pending;
        public int Attempts { get; set; }
        public DateTime NextAttemptOn { get; set; } = DateTime.UtcNow;
        public DateTime? LockedUntil { get; set; }
        public string? LastError { get; set; }
        public DateTime CreatedOn { get; set; } = DateTime.UtcNow;
        public DateTime? ProcessedOn { get; set; }
    }
}
