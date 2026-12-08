using System.ComponentModel.DataAnnotations;

namespace ATOGRegistration.Domain.Entities.Permission
{
    public class utblAppPermission
    {
        [Key]
        public int PermissionID { get; set; }
        public string PermissionKey { get; set; } = string.Empty;
        public string Description { get; set; } = string.Empty;
        public string Category { get; set; } = string.Empty;
        public string? RoutePath { get; set; }
    }
}
