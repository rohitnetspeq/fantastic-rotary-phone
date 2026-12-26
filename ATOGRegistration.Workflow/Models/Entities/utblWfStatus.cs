using ATOGRegistration.Workflow.Models.Enums;

namespace ATOGRegistration.Workflow.Models.Entities
{
    /// <summary>
    /// A status shown to users. Built-in rows (IsSystem, Id = <see cref="WfStatus"/> value) name and colour each
    /// workflow status. Custom rows (Id &gt;= 100) belong to one workflow status (Category) and either one service or,
    /// with no ServiceId, every service; a step or action picks one to show while the application is there.
    /// </summary>
    public class utblWfStatus
    {
        public int Id { get; set; }

        /// <summary>Null: available to every service.</summary>
        public Guid? ServiceId { get; set; }

        public string Name { get; set; } = string.Empty;
        public WfStatus Category { get; set; }

        /// <summary>Badge colour key: secondary, primary, info, success, warning, danger, dark, purple.</summary>
        public string Color { get; set; } = "secondary";
        public int SortOrder { get; set; }
        public bool IsSystem { get; set; }
        public bool IsActive { get; set; } = true;

        public string? CreatedById { get; set; }
        public DateTime CreatedOn { get; set; } = DateTime.UtcNow;
        public string? LastModifiedById { get; set; }
        public DateTime? LastModifiedOn { get; set; }

        public virtual utblWfService? Service { get; set; }
    }
}
