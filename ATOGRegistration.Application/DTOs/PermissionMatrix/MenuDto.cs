using System.ComponentModel.DataAnnotations;

namespace ATOGRegistration.Application.DTOs.PermissionMatrix
{
    /// <summary>The menu contexts (portals). Add a name here to create a new portal menu.</summary>
    public static class MenuContexts
    {
        public static readonly string[] All = { "Admin", "HQ", "District", "College" };
    }

    /// <summary>What the sidebar needs: already filtered for the user, so no permission data.</summary>
    public class MenuItemDto
    {
        public int Id { get; set; }
        public string Title { get; set; } = string.Empty;
        public string Icon { get; set; } = string.Empty;
        public string? Url { get; set; }
        public string? ComponentName { get; set; }
        public List<MenuItemDto> Children { get; set; } = new();
    }

    /// <summary>Used by the menu admin page, both to list and to save.</summary>
    public class MenuItemAdminDto
    {
        public int MenuItemID { get; set; }

        [Required, MaxLength(50)]
        public string Context { get; set; } = "Admin";

        public int? ParentMenuItemID { get; set; }

        [Required, MaxLength(200)]
        public string Title { get; set; } = string.Empty;

        [MaxLength(100)]
        public string? Icon { get; set; }

        [MaxLength(300)]
        public string? Url { get; set; }

        [MaxLength(100)]
        public string? ComponentName { get; set; }

        [MaxLength(150)]
        public string? PermissionKey { get; set; }

        [MaxLength(300)]
        public string? FallbackRoles { get; set; }

        public int SortOrder { get; set; }

        public bool IsActive { get; set; } = true;

        // ---- read-only, filled by the API when listing ----
        public bool PermissionKeyMissing { get; set; }
        public string? ParentTitle { get; set; }
    }

    /// <summary>Model of the menu admin page in the web project.</summary>
    public class MenuAdminWebDto
    {
        public string Context { get; set; } = "Admin";
        public List<string> Contexts { get; set; } = new();
        public List<MenuItemAdminDto> Items { get; set; } = new();
        public List<PermissionCatalogDto> Keys { get; set; } = new();
    }
}