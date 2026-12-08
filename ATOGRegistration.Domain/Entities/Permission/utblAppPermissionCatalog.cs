using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace ATOGRegistration.Domain.Entities.Permission
{
    public class utblAppPermissionCatalog
    {
        [Key]
        public int PermissionCatalogID { get; set; }

        [Required]
        [MaxLength(150)]
        public string PermissionKey { get; set; } = string.Empty;

        [Required]
        [MaxLength(100)]
        public string ModuleName { get; set; } = string.Empty;

        [Required]
        [MaxLength(200)]
        public string DisplayName { get; set; } = string.Empty;

        [MaxLength(500)]
        public string? BusinessDescription { get; set; }

        public int SortOrder { get; set; }

        public bool IsActive { get; set; } = true;
        public bool IsDisplayNameCustomized { get; set; } = false;

        public DateTime CreatedAt { get; set; } = DateTime.UtcNow;

        public DateTime? UpdatedAt { get; set; }
    }
}
