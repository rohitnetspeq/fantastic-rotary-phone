using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace ATOGRegistration.Domain.Entities.Permission
{
    public class utblAppPermissionGroupDetail
    {
        [Key]
        public long GroupDetailID { get; set; }

        public int GroupID { get; set; }

        [Required]
        [MaxLength(150)]
        public string PermissionKey { get; set; } = string.Empty;

        public DateTime CreatedAt { get; set; } = DateTime.UtcNow;

        public virtual utblAppPermissionGroup Group { get; set; } = null!;
    }
}
