using ATOGRegistration.Workflow.Models.Enums;

namespace ATOGRegistration.Workflow.Models.Entities
{
    public class utblWfUserRole
    {
        public string UserId { get; set; } = string.Empty;
        public int RoleId { get; set; }

        /// <summary>Sso assignments are replaced by every sync; Local ones are kept.</summary>
        public WfDirectorySource Source { get; set; } = WfDirectorySource.Local;
        public DateTime CreatedOn { get; set; } = DateTime.UtcNow;

        public virtual utblWfUser User { get; set; } = null!;
        public virtual utblWfRole Role { get; set; } = null!;
    }
}
