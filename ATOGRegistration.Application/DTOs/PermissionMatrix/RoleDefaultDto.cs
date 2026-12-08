using System.ComponentModel.DataAnnotations;

namespace ATOGRegistration.Application.DTOs.PermissionMatrix
{
    /// <summary>One role and the permission groups it receives automatically.</summary>
    public class RoleDefaultDto
    {
        public string RoleName { get; set; } = string.Empty;
        public List<int> GroupIDs { get; set; } = new();
        public List<string> GroupNames { get; set; } = new();

        /// <summary>False when the role is no longer in the role source (renamed, removed or deactivated).</summary>
        public bool RoleExists { get; set; } = true;
    }

    public class RoleDefaultSaveDto
    {
        [Required, MaxLength(100)]
        public string RoleName { get; set; } = string.Empty;

        /// <summary>The complete list of default groups for this role (replaces what was there).</summary>
        public List<int> GroupIDs { get; set; } = new();

        public string? ModifiedBy { get; set; }
    }

    /// <summary>Model of the Role Defaults page in the web project.</summary>
    public class RoleDefaultsWebDto
    {
        public List<RoleDefaultDto> Roles { get; set; } = new();
        public List<PermissionGroupDto> Groups { get; set; } = new();
    }
}