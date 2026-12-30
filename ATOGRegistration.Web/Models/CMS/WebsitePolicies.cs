using System.ComponentModel.DataAnnotations;

namespace ATOGRegistration.Web.Models.CMS
{
    public record PublishedWebsitePolicy(string Key, string Title, string Html);
    public record WebsitePolicyDraft(string Key, string Title, string Html, string? Version, bool IsPublished, DateTime? PublishedAt);
    public record WebsitePolicyListItem(string Key, string Title, bool IsPublished, DateTime UpdatedAt, DateTime? PublishedAt, string Version);

    public class WebsitePolicyEditModel
    {
        public string? Key { get; set; }
        [Required, StringLength(200)]
        public string Title { get; set; } = string.Empty;
        [Required, StringLength(100000)]
        public string Html { get; set; } = string.Empty;
        public string? Version { get; set; }
        public bool IsPublished { get; set; }
    }

}
