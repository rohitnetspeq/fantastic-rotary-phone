namespace ATOGRegistration.Workflow.Models.Entities
{
    /// <summary>One run of the sign-on server sync, shown on the users and roles screen.</summary>
    public class utblWfDirectorySync
    {
        public long Id { get; set; }
        public DateTime StartedOn { get; set; } = DateTime.UtcNow;
        public DateTime? CompletedOn { get; set; }
        public bool Success { get; set; }
        public int Roles { get; set; }
        public int Users { get; set; }
        /// <summary>Users the sign-on server no longer lists for this application; their sign-on roles were removed.</summary>
        public int RolesRemoved { get; set; }
        public string? Message { get; set; }

        /// <summary>Who pressed "Sync now"; null for the scheduled sync.</summary>
        public string? StartedById { get; set; }
    }
}
