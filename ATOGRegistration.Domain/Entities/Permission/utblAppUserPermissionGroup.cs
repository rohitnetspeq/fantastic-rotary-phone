using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace ATOGRegistration.Domain.Entities.Permission
{
    public class utblAppUserPermissionGroup
    {
        [Key]
        public long UserPermissionGroupID { get; set; }

        [Required]
        [MaxLength(450)]
        public string UserId { get; set; } = string.Empty;

        public int GroupID { get; set; }

        [MaxLength(450)]
        public string? GrantedBy { get; set; }

        public DateTime GrantedAt { get; set; } = DateTime.UtcNow;

        public virtual utblAppPermissionGroup Group { get; set; } = null!;
    }
}
