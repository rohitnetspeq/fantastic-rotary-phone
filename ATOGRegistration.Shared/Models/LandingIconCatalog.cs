namespace ATOGRegistration.Shared.Models
{
    public sealed record LandingIcon(string Key, string Label);

    public static class LandingIconCatalog
    {
        public static IReadOnlyList<LandingIcon> Icons { get; } = Array.AsReadOnly(new[]
        {
            new LandingIcon("user", "Person"),
            new LandingIcon("users", "People"),
            new LandingIcon("user-check", "Eligibility"),
            new LandingIcon("id-card", "Identity card"),
            new LandingIcon("file-lines", "Document"),
            new LandingIcon("file-circle-check", "Verified document"),
            new LandingIcon("file-pdf", "PDF document"),
            new LandingIcon("clipboard-check", "Checklist"),
            new LandingIcon("list-check", "Tasks"),
            new LandingIcon("building", "Office"),
            new LandingIcon("location-dot", "Location"),
            new LandingIcon("phone", "Telephone"),
            new LandingIcon("envelope", "Email"),
            new LandingIcon("circle-info", "Information"),
            new LandingIcon("circle-question", "Help"),
            new LandingIcon("circle-check", "Confirmed"),
            new LandingIcon("check", "Check"),
            new LandingIcon("triangle-exclamation", "Important notice"),
            new LandingIcon("bullhorn", "Announcement"),
            new LandingIcon("download", "Download"),
            new LandingIcon("link", "Link"),
            new LandingIcon("calendar", "Calendar"),
            new LandingIcon("clock", "Time"),
            new LandingIcon("indian-rupee-sign", "Fees"),
            new LandingIcon("shield-halved", "Security"),
            new LandingIcon("globe", "Website"),
            new LandingIcon("mountain", "Mountain"),
            new LandingIcon("person-hiking", "Trekking"),
            new LandingIcon("certificate", "Certificate"),
            new LandingIcon("laptop", "Online Application"),
            new LandingIcon("compass", "Adventure"),
            new LandingIcon("map-location-dot", "Tourism"),
            new LandingIcon("compass", "Compass"),
        });

        private static readonly HashSet<string> Keys = Icons.Select(x => x.Key).ToHashSet(StringComparer.Ordinal);

        public static bool Contains(string? key) => key != null && Keys.Contains(key);
    }
}
