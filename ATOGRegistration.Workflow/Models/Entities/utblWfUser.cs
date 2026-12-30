using ATOGRegistration.Workflow.Models.Enums;

namespace ATOGRegistration.Workflow.Models.Entities
{
    /// <summary>
    /// A user in the workflow's own directory, for hosts whose users are not in their database (single sign-on).
    /// Id is the user id the host signs people in with (the SSO "sub"), so tasks and audit use the same id.
    /// </summary>
    public class utblWfUser
    {
        public string Id { get; set; } = string.Empty;
        public string DisplayName { get; set; } = string.Empty;
        public string? Email { get; set; }
        public string? Mobile { get; set; }
        public bool IsActive { get; set; } = true;
        public WfDirectorySource Source { get; set; } = WfDirectorySource.Local;

        public DateTime CreatedOn { get; set; } = DateTime.UtcNow;
        public DateTime? LastSignInOn { get; set; }
        public DateTime? LastSyncedOn { get; set; }

        public virtual ICollection<utblWfUserRole> Roles { get; set; } = new List<utblWfUserRole>();
    }
}
