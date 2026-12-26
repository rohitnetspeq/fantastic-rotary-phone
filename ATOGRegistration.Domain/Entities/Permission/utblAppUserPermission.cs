using System.ComponentModel.DataAnnotations;

namespace ATOGRegistration.Domain.Entities.Permission
{
    public class utblAppUserPermission
    {
        [Key]
        public long Id { get; set; }
        public string UserId { get; set; } = string.Empty;
        public string PermissionKey { get; set; } = string.Empty;
        public string GrantedBy { get; set; } = string.Empty;
        public DateTime GrantedAt { get; set; } = DateTime.UtcNow;


        //public virtual utblAppPermission Permission { get; set; } = null!;
    }
}
