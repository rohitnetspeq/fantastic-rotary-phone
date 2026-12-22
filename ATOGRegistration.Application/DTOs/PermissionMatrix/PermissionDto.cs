using Newtonsoft.Json;

namespace ATOGRegistration.Application.DTOs.PermissionMatrix
{
    public class UserPermissionManageDto
    {
        public string UserId { get; set; } = string.Empty;
        public List<string> PermissionKeys { get; set; } = new();
        //public List<long> GroupIds { get; set; } = new();
        public string? GrantedBy { get; set; }
    }
    public class AppPermissionListItemDto
    {
        public int PermissionID { get; set; }
        public string PermissionKey { get; set; } = string.Empty;
        public string Description { get; set; } = string.Empty;
        public string Category { get; set; } = string.Empty;
        public string? RoutePath { get; set; }
    }
    public class AppPermissionKeyGroupDto
    {
        public string PermissionKey { get; set; } = string.Empty;
        public List<AppPermissionListItemDto> Permissions { get; set; } = new();
        public bool UserHasPermission { get; set; } = false;
        public string DisplayName { get; set; } = string.Empty;
        public string? BusinessDescription { get; set; }
        public List<string> ViaGroups { get; set; } = new();   // NEW: groups that already grant this key
    }

    public class AppPermissionUpdateDto
    {
        [JsonProperty("PermissionID")]
        public int PermissionID { get; set; }
        [JsonProperty("PermissionKey")]
        public string PermissionKey { get; set; } = string.Empty;
    }
    public class UserAppPermissionManageWebDto
    {
        public List<AppPermissionKeyGroupDto> Permissions { get; set; } = new();
        public UserViewDto? UserDetails { get; set; }
        public List<UserPermissionGroupDto> Groups { get; set; } = new();   // NEW
    }

    public class PermissionCatalogListItemWebDto
    {
        public PermissionCatalogDto Catalog { get; set; } = new();
        public List<AppPermissionListItemDto> Endpoints { get; set; } = new();
    }

    public class UserGroupKeyDto
    {
        public string PermissionKey { get; set; } = string.Empty;
        public string GroupName { get; set; } = string.Empty;
    }

    public class UserPermissionSummaryDto
    {
        public List<string> DirectKeys { get; set; } = new();
        public List<UserGroupKeyDto> GroupKeys { get; set; } = new();
    }

    public class UserAccessAssignDto
    {
        public string UserId { get; set; } = string.Empty;
        public List<int> GroupIDs { get; set; } = new();
        public List<string> PermissionKeys { get; set; } = new();
        public string? GrantedBy { get; set; }
    }
}
