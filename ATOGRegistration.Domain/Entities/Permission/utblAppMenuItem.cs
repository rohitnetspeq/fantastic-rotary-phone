using System.ComponentModel.DataAnnotations;

namespace ATOGRegistration.Domain.Entities.Permission
{
    public class utblAppMenuItem
    {
        [Key]
        public int MenuItemID { get; set; }

        [Required, MaxLength(50)]
        public string Context { get; set; } = "Admin";

        /// <summary>Null = top level. Only two levels are supported (group, then items).</summary>
        public int? ParentMenuItemID { get; set; }

        [Required, MaxLength(200)]
        public string Title { get; set; } = string.Empty;

        /// <summary>CSS classes of the icon, e.g. "fa fa-cog".</summary>
        [Required, MaxLength(100)]
        public string Icon { get; set; } = "fa fa-circle";

        /// <summary>The page this item opens, e.g. "/Permission/Groups". Must start with "/". Empty for a group.</summary>
        [MaxLength(300)]
        public string? Url { get; set; }

        // Legacy link columns, replaced by Url. They are no longer read or written; drop them when convenient.
        [MaxLength(100)]
        public string? Area { get; set; }

        [MaxLength(100)]
        public string? Controller { get; set; }

        [MaxLength(100)]
        public string? Action { get; set; }

        /// <summary>Render this view component instead of a link, e.g. "DashboardList".</summary>
        [MaxLength(100)]
        public string? ComponentName { get; set; }

        /// <summary>The permission key that unlocks this item. Empty = no permission needed.</summary>
        [MaxLength(150)]
        public string? PermissionKey { get; set; }

        /// <summary>Comma-separated roles that also see this item (transitional fallback).</summary>
        [MaxLength(300)]
        public string? FallbackRoles { get; set; }

        public int SortOrder { get; set; }

        public bool IsActive { get; set; } = true;

        public DateTime CreatedAt { get; set; } = DateTime.UtcNow;

        public DateTime? UpdatedAt { get; set; }
    }
}