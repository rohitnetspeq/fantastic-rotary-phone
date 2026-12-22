using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace ATOGRegistration.Application.DTOs.PermissionMatrix
{
    public class PermissionCatalogDto
    {
        public int PermissionCatalogID { get; set; }
        public string PermissionKey { get; set; } = string.Empty;
        public string ModuleName { get; set; } = string.Empty;
        public string DisplayName { get; set; } = string.Empty;
        public string? BusinessDescription { get; set; }
        public int SortOrder { get; set; }
        public bool IsActive { get; set; } = true;
        public bool UserHasPermission { get; set; }
        public string? NewPermissionKey { get; set; }
    }

    public class PermissionCatalogUpdateDto
    {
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
        [MaxLength(150)]
        public string? NewPermissionKey { get; set; }
    }

    public class PermissionGroupDto
    {
        public int GroupID { get; set; }
        public string GroupName { get; set; } = string.Empty;
        public string? Description { get; set; }
        public bool IsActive { get; set; }
        public int PermissionCount { get; set; }
    }

    public class PermissionGroupManageDto
    {
        public int GroupID { get; set; }

        [Required]
        [MaxLength(150)]
        public string GroupName { get; set; } = string.Empty;

        [MaxLength(500)]
        public string? Description { get; set; }

        public bool IsActive { get; set; } = true;

        public string? ModifiedBy { get; set; }
    }

    public class PermissionGroupAssignDto
    {
        public int GroupID { get; set; }

        public List<string> PermissionKeys { get; set; } = new();

        public string? ModifiedBy { get; set; }
    }

    public class UserPermissionGroupAssignDto
    {
        public string UserId { get; set; } = string.Empty;

        public List<int> GroupIDs { get; set; } = new();

        public string? GrantedBy { get; set; }
    }

    public class UserPermissionGroupDto
    {
        public int GroupID { get; set; }
        public string GroupName { get; set; } = string.Empty;
        public string? Description { get; set; }
        public bool UserHasGroup { get; set; }
        public List<string> PermissionKeys { get; set; } = new();
        public List<string> ViaRoles { get; set; } = new();
    }

    public class PermissionGroupManageWebDto
    {
        public PermissionGroupManageDto Group { get; set; } = new();

        public List<PermissionCatalogDto> Permissions { get; set; } = new();
    }

    public class UserPermissionGroupManageWebDto
    {
        public UserViewDto? UserDetails { get; set; }

        public List<UserPermissionGroupDto> Groups { get; set; } = new();
    }
}
