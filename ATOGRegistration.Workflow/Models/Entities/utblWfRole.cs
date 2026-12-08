using ATOGRegistration.Workflow.Models.Enums;

namespace ATOGRegistration.Workflow.Models.Entities
{
    /// <summary>A role in the workflow's own directory. Workflow steps refer to roles by Name.</summary>
    public class utblWfRole
    {
        public int Id { get; set; }
        public string Name { get; set; } = string.Empty;
        public string? Description { get; set; }

        /// <summary>The role's id on the single sign-on server (Source = Sso).</summary>
        public string? ExternalId { get; set; }

        public bool IsActive { get; set; } = true;
        public WfDirectorySource Source { get; set; } = WfDirectorySource.Local;
        public DateTime CreatedOn { get; set; } = DateTime.UtcNow;
        public DateTime? LastSyncedOn { get; set; }

        public virtual ICollection<utblWfUserRole> Users { get; set; } = new List<utblWfUserRole>();
    }
}
