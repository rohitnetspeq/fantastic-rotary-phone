namespace ATOGRegistration.CMS.Models
{
    public static class LandingLayouts
    {
        public const string Cards = "cards";
        public const string Steps = "steps";
        public const string Resources = "resources";
        public const string Accordion = "accordion";
        public const string RichText = "rich-text";
    }

    public sealed class LandingAction
    {
        public string Label { get; set; } = string.Empty;
        public string Kind { get; set; } = string.Empty;
        public string? Target { get; set; }
        public bool Primary { get; set; }
    }

    public sealed class LandingContent
    {
        public string? Html { get; set; }
        public string? Presentation { get; set; }
        public List<LandingAction> Actions { get; set; } = new();
        public List<LandingContentItem> Items { get; set; } = new();
    }

    public sealed class LandingContentItem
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
        public List<LandingAction> Actions { get; set; } = new();
    }

    public sealed class LandingDetailPageInput
    {
        public string Key { get; set; } = string.Empty;
        public string Title { get; set; } = string.Empty;
        public string Html { get; set; } = string.Empty;
    }

    public sealed class SaveLandingSectionRequest
    {
        public string Title { get; set; } = string.Empty;
        public string? Subtitle { get; set; }
        public string? Eyebrow { get; set; }
        public string Layout { get; set; } = LandingLayouts.Cards;
        public LandingContent Content { get; set; } = new();
        public List<LandingDetailPageInput> DetailPages { get; set; } = new();
        public bool ShowInNavigation { get; set; }
        public string? NavigationLabel { get; set; }
        public int DesiredOrder { get; set; }
        public string? Version { get; set; }
    }

    public sealed record LandingSectionDto(
        string Key, bool IsRequired, bool IsPublished, int? PublishedOrder,
        DateTime UpdatedAt, DateTime? PublishedAt, string Version,
        SaveLandingSectionRequest Draft);

    public sealed record PublishedLandingSectionDto(
        string Key, int Order, string Title, string? Subtitle, string? Eyebrow,
        string Layout, LandingContent Content, bool ShowInNavigation, string? NavigationLabel,
        IReadOnlyList<LandingDetailPageInput> DetailPages);
}
