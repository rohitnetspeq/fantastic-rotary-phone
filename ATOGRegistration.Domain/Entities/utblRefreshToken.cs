using System.ComponentModel.DataAnnotations;

namespace ATOGRegistration.Domain.Entities
{
    public class utblRefreshToken
    {
        [Key]
        public long RefreshTokenID { get; set; }
        [Required]
        [MaxLength(450)]
        public string UserID { get; set; } = string.Empty;
        [Required]
        [MaxLength(128)]
        public string TokenHash { get; set; } = string.Empty;
        public DateTime CreatedOn { get; set; } = DateTime.UtcNow;
        public DateTime ExpiresOn { get; set; }
        public DateTime? RevokedOn { get; set; }
        [MaxLength(128)]
        public string? ReplacedByTokenHash { get; set; }
        [MaxLength(100)]
        public string? CreatedByIp { get; set; }
        [MaxLength(100)]
        public string? RevokedByIp { get; set; }
        public bool IsActive => RevokedOn == null && DateTime.UtcNow < ExpiresOn;
    }
}
