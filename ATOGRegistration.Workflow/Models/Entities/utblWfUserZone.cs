using ATOGRegistration.Workflow.Models.Enums;

namespace ATOGRegistration.Workflow.Models.Entities
{
    /// <summary>
    /// A district, block or GPU a user works in, for steps limited to a zone. Kept by the workflow (not the sign-on
    /// server) and used by the built-in directories; hosts with their own zone tables use their own adapter.
    /// </summary>
    public class utblWfUserZone
    {
        public long Id { get; set; }
        public string UserId { get; set; } = string.Empty;
        public WfZoneLevel ZoneLevel { get; set; }
        public long? DistrictID { get; set; }
        public long? BlockID { get; set; }
        public long? GPUID { get; set; }
        public string? CreatedById { get; set; }
        public DateTime CreatedOn { get; set; } = DateTime.UtcNow;
    }
}
