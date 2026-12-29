using System.ComponentModel.DataAnnotations;

namespace ATOGRegistration.Web.Models.CMS
{
    public static class LandingLayouts
    {
        public const string Cards = "cards";
        public const string Steps = "steps";
        public const string Resources = "resources";
        public const string Accordion = "accordion";
        public const string RichText = "rich-text";
    }

    public sealed class LandingActionModel
    {
        public string Label { get; set; } = string.Empty;
        public string Kind { get; set; } = string.Empty;
        public string? Target { get; set; }
        public bool Primary { get; set; }
    }

    public sealed class LandingContentModel
    {
        public string? Html { get; set; }
        public string? Presentation { get; set; }
        public List<LandingActionModel> Actions { get; set; } = new();
        public List<LandingContentItemModel> Items { get; set; } = new();
    }

    public sealed class LandingContentItemModel
    {
        public string Title { get; set; } = string.Empty;
        public string? Html { get; set; }
        public string? Icon { get; set; }
        public string? PillLabel { get; set; }
        public string? FooterText { get; set; }
        public string? Category { get; set; }
        public DateTime? PublicationDate { get; set; }
        public DateTime? ExpiryDate { get; set; }
        public bool IsImportant { get; set; }
        public string? ExternalUrl { get; set; }
        public string? DetailPageKey { get; set; }
        public string? AssetKey { get; set; }
        public string? ActionLabel { get; set; }
        public List<LandingActionModel> Actions { get; set; } = new();
    }

    public sealed class LandingDetailPageModel
    {
        public string Key { get; set; } = string.Empty;
        public string Title { get; set; } = string.Empty;
        public string Html { get; set; } = string.Empty;
    }

    public sealed class LandingSectionEditModel
    {
        public string? Key { get; set; }
        [Required, StringLength(200)] public string Title { get; set; } = string.Empty;
        [StringLength(500)] public string? Subtitle { get; set; }
        [StringLength(200)] public string? Eyebrow { get; set; }
        [Required] public string Layout { get; set; } = LandingLayouts.Cards;
        public LandingContentModel Content { get; set; } = new();
        public List<LandingDetailPageModel> DetailPages { get; set; } = new();
        public string ContentJson { get; set; } = "{}";
        public string DetailPagesJson { get; set; } = "[]";
        public bool ShowInNavigation { get; set; }
        [StringLength(200)] public string? NavigationLabel { get; set; }
        [Range(0, 10000)] public int DesiredOrder { get; set; }
        public string? Version { get; set; }
        public bool IsPublished { get; set; }
        public bool IsRequired { get; set; }
    }

    public sealed record LandingSectionListItem(string Key, bool IsRequired, bool IsPublished, int? PublishedOrder,
        DateTime UpdatedAt, DateTime? PublishedAt, string Version, LandingSectionEditModel Draft);

    public sealed record LandingAssetInfoResult(string Key, string FileName, long Length, bool CanPreview);

    public sealed record LandingAssetUploadResult(string Key, string FileName, string ContentType, long Length, string PublishedUrl);

    public sealed record PublishedLandingSection(string Key, int Order, string Title, string? Subtitle, string? Eyebrow,
        string Layout, LandingContentModel Content, bool ShowInNavigation, string? NavigationLabel,
        IReadOnlyList<LandingDetailPageModel> DetailPages);
}
