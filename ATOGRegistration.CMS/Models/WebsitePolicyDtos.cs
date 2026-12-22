using System.ComponentModel.DataAnnotations;

namespace ATOGRegistration.CMS.Models
{
    public record PublishedPolicyDto(string Key, string Title, string Html);
    public record PolicyDraftDto(string Key, string Title, string Html, string? Version, bool IsPublished, DateTime? PublishedAt);
    public record PolicyListItemDto(string Key, string Title, bool IsPublished, DateTime UpdatedAt, DateTime? PublishedAt, string Version);

    public class SavePolicyDraftRequest
    {
        [Required, StringLength(200)]
        public string Title { get; set; } = string.Empty;
        [Required, StringLength(100000)]
        public string Html { get; set; } = string.Empty;
        public string? Version { get; set; }
    }

    public class PublishPolicyRequest
    {
        [Required]
        public string Version { get; set; } = string.Empty;
    }
}
