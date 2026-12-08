using ATOGRegistration.Workflow.Models.Enums;

namespace ATOGRegistration.Workflow.Models.Entities
{
    /// <summary>
    /// One version of a workflow graph. Published versions are immutable; editing creates a new draft version.
    /// Running instances stay pinned to the version they started on.
    /// </summary>
    public class utblWfDefinition
    {
        public Guid Id { get; set; } = Guid.NewGuid();
        public string Code { get; set; } = string.Empty;
        public string Name { get; set; } = string.Empty;
        public string? Description { get; set; }
        public int Version { get; set; } = 1;
        public WfDefinitionStatus Status { get; set; } = WfDefinitionStatus.Draft;
        public bool IsLatestPublished { get; set; }
        public int SchemaVersion { get; set; } = 1;

        /// <summary>Engine graph: nodes and connections.</summary>
        public string DefinitionJson { get; set; } = string.Empty;

        /// <summary>Canvas-only data (positions, zoom); never read by the engine.</summary>
        public string? LayoutJson { get; set; }

        public string CreatedById { get; set; } = string.Empty;
        public DateTime CreatedOn { get; set; } = DateTime.UtcNow;
        public string? LastModifiedById { get; set; }
        public DateTime? LastModifiedOn { get; set; }
        public string? PublishedById { get; set; }
        public DateTime? PublishedOn { get; set; }

        public byte[] RowVersion { get; set; } = Array.Empty<byte>();

        public virtual ICollection<utblWfInstance> Instances { get; set; } = new List<utblWfInstance>();
    }
}
