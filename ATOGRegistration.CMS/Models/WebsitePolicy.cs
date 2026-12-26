namespace ATOGRegistration.CMS.Models
{
    public class WebsitePolicy
    {
        public long Id { get; set; }
        public string Key { get; set; } = string.Empty;
        public string DraftTitle { get; set; } = string.Empty;
        public string DraftHtml { get; set; } = string.Empty;
        public string? PublishedTitle { get; set; }
        public string? PublishedHtml { get; set; }
        public string UpdatedBy { get; set; } = string.Empty;
        public DateTime UpdatedAt { get; set; }
        public string? PublishedBy { get; set; }
        public DateTime? PublishedAt { get; set; }
        public byte[] RowVersion { get; set; } = Array.Empty<byte>();
    }
}
