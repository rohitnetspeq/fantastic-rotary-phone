using ATOGRegistration.Workflow.Models.Enums;
using System.ComponentModel.DataAnnotations;

namespace ATOGRegistration.Workflow.Models.Dtos.Directory
{
    /// <summary>What the users and roles screen can show and change in this host.</summary>
    public class DirectoryInfoDto
    {
        public WfDirectoryMode Mode { get; set; }
        public string Description { get; set; } = string.Empty;

        /// <summary>Users and roles can be listed (built-in directories).</summary>
        public bool CanBrowse { get; set; }

        /// <summary>Administrators can add users, roles and role assignments of their own.</summary>
        public bool CanEditLocal { get; set; }

        /// <summary>A sign-on server is configured to copy users and roles from.</summary>
        public bool SyncConfigured { get; set; }

        public DirectorySyncDto? LastSync { get; set; }
    }

    public class DirectoryUserQuery
    {
        public string? Search { get; set; }
        public string? Role { get; set; }
        public bool IncludeInactive { get; set; }
        public int PageNumber { get; set; } = 1;
        public int PageSize { get; set; } = 20;
    }

    public class DirectoryUserDto
    {
        public string UserId { get; set; } = string.Empty;
        public string DisplayName { get; set; } = string.Empty;
        public string? Email { get; set; }
        public string? Mobile { get; set; }
        public bool IsActive { get; set; }

        /// <summary>Local or Sso for the built-in directory; null for the host's Identity tables.</summary>
        public WfDirectorySource? Source { get; set; }
        public DateTime? LastSignInOn { get; set; }
        public List<DirectoryUserRoleDto> Roles { get; set; } = new();
        /// <summary>The user's jurisdiction mappings (Jurisdictions → Officers).</summary>
        public int JurisdictionCount { get; set; }
    }

    public class DirectoryUserDetailDto : DirectoryUserDto
    {
    }

    public class DirectoryUserRoleDto
    {
        public string Name { get; set; } = string.Empty;

        /// <summary>Sso assignments come from the sign-on server and are read-only here.</summary>
        public WfDirectorySource? Source { get; set; }
    }

    public class DirectoryRoleDto
    {
        public int? Id { get; set; }
        public string Name { get; set; } = string.Empty;
        public string? Description { get; set; }
        public WfDirectorySource? Source { get; set; }
        public bool IsActive { get; set; }
        public int UserCount { get; set; }
    }

    public class SaveDirectoryUserRequest
    {
        /// <summary>The id the user signs in with (the sign-on server's user id).</summary>
        [Required, StringLength(450)]
        public string UserId { get; set; } = string.Empty;

        [Required, StringLength(200)]
        public string DisplayName { get; set; } = string.Empty;

        [StringLength(256), EmailAddress]
        public string? Email { get; set; }

        [StringLength(20)]
        public string? Mobile { get; set; }

        public bool IsActive { get; set; } = true;
    }

    public class SaveDirectoryRoleRequest
    {
        public int? Id { get; set; }

        [Required, StringLength(256)]
        public string Name { get; set; } = string.Empty;

        [StringLength(500)]
        public string? Description { get; set; }

        public bool IsActive { get; set; } = true;
    }

    public class SetUserRolesRequest
    {
        /// <summary>Role names assigned here (sign-on assignments are kept as they are).</summary>
        public List<string> Roles { get; set; } = new();
    }

    public class DirectorySyncDto
    {
        public DateTime StartedOn { get; set; }
        public DateTime? CompletedOn { get; set; }
        public bool Success { get; set; }
        public int Roles { get; set; }
        public int Users { get; set; }
        /// <summary>Users the sign-on server no longer lists for this application; their sign-on roles were removed.</summary>
        public int RolesRemoved { get; set; }
        public string? Message { get; set; }
    }

    /// <summary>A user who just signed in, passed by the host (from the sign-on token) so the directory knows them.</summary>
    public class DirectorySignIn
    {
        public string UserId { get; set; } = string.Empty;
        public string? DisplayName { get; set; }
        public string? Email { get; set; }
        public string? Mobile { get; set; }
    }
}
