namespace ATOGRegistration.Domain.Entities
{
    /// <summary>
    /// The site's name, department, footer and logo, as the ATOGRegistration SuperAdmin sets them (Admin → Branding). One row (Id 1);
    /// shown in the sidebar, the browser title, the footer and the sign-in pages.
    /// </summary>
    public class utblGenSiteBranding
    {
        public int Id { get; set; }

        /// <summary>Short name: sidebar heading and sign-in page title, e.g. "eServices".</summary>
        public string ShortName { get; set; } = string.Empty;

        /// <summary>Line under the short name in the sidebar.</summary>
        public string? Tagline { get; set; }

        /// <summary>Full name of the system, under the title on the sign-in page.</summary>
        public string? FullName { get; set; }

        /// <summary>The department running it: sidebar footer and sign-in page.</summary>
        public string? DepartmentName { get; set; }

        /// <summary>A few lines about the system on the sign-in page.</summary>
        public string? LoginDescription { get; set; }

        /// <summary>Browser tab title.</summary>
        public string? BrowserTitle { get; set; }

        /// <summary>Footer text after "© {year}".</summary>
        public string? FooterText { get; set; }

        /// <summary>Shown in place of the logo while none is uploaded (1–3 letters).</summary>
        public string? LogoInitials { get; set; }

        public byte[]? Logo { get; set; }
        public string? LogoContentType { get; set; }

        public string? LastModifiedById { get; set; }
        public DateTime LastModifiedOn { get; set; } = DateTime.UtcNow;
    }
}
