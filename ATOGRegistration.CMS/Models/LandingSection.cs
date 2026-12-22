namespace ATOGRegistration.CMS.Models
{
    public class LandingSection
    {
        public long Id { get; set; }
        public string Key { get; set; } = string.Empty;
        public bool IsRequired { get; set; }
        public int? PublishedOrder { get; set; }
        public long? DraftRevisionId { get; set; }
        public long? PublishedRevisionId { get; set; }
        public DateTime UpdatedAt { get; set; }
        public string UpdatedBy { get; set; } = string.Empty;
        public DateTime? PublishedAt { get; set; }
        public string? PublishedBy { get; set; }
        public byte[] RowVersion { get; set; } = Array.Empty<byte>();
        public ICollection<LandingSectionRevision> Revisions { get; set; } = new List<LandingSectionRevision>();
    }

    public class LandingSectionRevision
    {
        public long Id { get; set; }
        public long SectionId { get; set; }
        public LandingSection Section { get; set; } = null!;
        public string Title { get; set; } = string.Empty;
        public string? Subtitle { get; set; }
        public string? Eyebrow { get; set; }
        public string Layout { get; set; } = string.Empty;
        public int ContentVersion { get; set; }
        public string ContentJson { get; set; } = string.Empty;
        public bool ShowInNavigation { get; set; }
        public string? NavigationLabel { get; set; }
        public int DesiredOrder { get; set; }
        public DateTime CreatedAt { get; set; }
        public string CreatedBy { get; set; } = string.Empty;
        public ICollection<LandingDetailPageRevision> DetailPages { get; set; } = new List<LandingDetailPageRevision>();
        public ICollection<LandingRevisionAsset> Assets { get; set; } = new List<LandingRevisionAsset>();
    }

    public class LandingDetailPageRevision
    {
        public long Id { get; set; }
        public long SectionRevisionId { get; set; }
        public LandingSectionRevision SectionRevision { get; set; } = null!;
        public string Key { get; set; } = string.Empty;
        public string Title { get; set; } = string.Empty;
        public string Html { get; set; } = string.Empty;
    }

    public class LandingAsset
    {
        public long Id { get; set; }
        public string Key { get; set; } = string.Empty;
        public string OriginalFileName { get; set; } = string.Empty;
        public string ContentType { get; set; } = string.Empty;
        public long Length { get; set; }
        public string PrivatePath { get; set; } = string.Empty;
        public string? PublishedPath { get; set; }
        public DateTime CreatedAt { get; set; }
        public string CreatedBy { get; set; } = string.Empty;
        public ICollection<LandingRevisionAsset> Revisions { get; set; } = new List<LandingRevisionAsset>();
    }

    public class LandingRevisionAsset
    {
        public long SectionRevisionId { get; set; }
        public LandingSectionRevision SectionRevision { get; set; } = null!;
        public long AssetId { get; set; }
        public LandingAsset Asset { get; set; } = null!;
    }
}
