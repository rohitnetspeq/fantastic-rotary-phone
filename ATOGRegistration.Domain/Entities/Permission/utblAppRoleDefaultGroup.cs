using System.ComponentModel.DataAnnotations;

namespace ATOGRegistration.Domain.Entities.Permission
{
    /// <summary>
    /// "Everyone who holds role RoleName automatically gets permission group GroupID."
    /// Nothing is copied to the user: these defaults are worked out whenever permissions are loaded.
    /// </summary>
    public class utblAppRoleDefaultGroup
    {
        [Key]
        public int RoleDefaultID { get; set; }

        /// <summary>The role name exactly as it appears in the user's role claim (case does not matter).</summary>
        [Required, MaxLength(100)]
        public string RoleName { get; set; } = string.Empty;

        public int GroupID { get; set; }

        public DateTime CreatedAt { get; set; } = DateTime.UtcNow;

        [MaxLength(200)]
        public string? CreatedBy { get; set; }
    }
}