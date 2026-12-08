using System.ComponentModel.DataAnnotations;

namespace ATOGRegistration.Application.DTOs
{
    /// <summary>The site's name, department, footer and logo (Admin → Branding), as every page shows them.</summary>
    public class SiteBrandingDto
    {
        public string ShortName { get; set; } = "eServices";
        public string? Tagline { get; set; }
        public string? FullName { get; set; }
        public string? DepartmentName { get; set; }
        public string? LoginDescription { get; set; }
        public string? BrowserTitle { get; set; }
        public string? FooterText { get; set; }
        public string? LogoInitials { get; set; }

        /// <summary>A logo is uploaded (served by the web app at /Branding/Logo).</summary>
        public bool HasLogo { get; set; }

        /// <summary>Changes when the branding is saved: added to the logo's address so browsers fetch the new one.</summary>
        public long Version { get; set; }

        /// <summary>The browser title, or the short name with the tagline.</summary>
        public string Title => !string.IsNullOrWhiteSpace(BrowserTitle) ? BrowserTitle!
            : string.IsNullOrWhiteSpace(Tagline) ? ShortName : $"{ShortName} - {Tagline}";

        /// <summary>The initials shown while no logo is uploaded.</summary>
        public string Initials => !string.IsNullOrWhiteSpace(LogoInitials) ? LogoInitials!.Trim()
            : new string(ShortName.Where(char.IsLetterOrDigit).Take(2).ToArray()).ToUpperInvariant();
    }

    /// <summary>The ATOGRegistration SuperAdmin's changes (Admin → Branding).</summary>
    public class SiteBrandingSaveDto
    {
        [Required(ErrorMessage = "Enter the short name.")]
        [StringLength(60, ErrorMessage = "The short name is at most 60 characters.")]
        [Display(Name = "Short name")]
        public string ShortName { get; set; } = string.Empty;

        [StringLength(120, ErrorMessage = "The tagline is at most 120 characters.")]
        public string? Tagline { get; set; }

        [StringLength(200, ErrorMessage = "The full name is at most 200 characters.")]
        [Display(Name = "Full name")]
        public string? FullName { get; set; }

        [StringLength(200, ErrorMessage = "The department is at most 200 characters.")]
        [Display(Name = "Department")]
        public string? DepartmentName { get; set; }

        [StringLength(1000, ErrorMessage = "The description is at most 1000 characters.")]
        [Display(Name = "Sign-in page description")]
        public string? LoginDescription { get; set; }

        [StringLength(120, ErrorMessage = "The browser title is at most 120 characters.")]
        [Display(Name = "Browser title")]
        public string? BrowserTitle { get; set; }

        [StringLength(200, ErrorMessage = "The footer is at most 200 characters.")]
        [Display(Name = "Footer")]
        public string? FooterText { get; set; }

        [StringLength(3, ErrorMessage = "Use at most 3 letters.")]
        [Display(Name = "Initials")]
        public string? LogoInitials { get; set; }

        /// <summary>A new logo (base64), or null to keep the current one.</summary>
        public string? LogoBase64 { get; set; }
        public string? LogoContentType { get; set; }

        /// <summary>Remove the logo (the initials are shown).</summary>
        public bool RemoveLogo { get; set; }
    }

    public class SiteLogoDto
    {
        public byte[] Content { get; set; } = Array.Empty<byte>();
        public string ContentType { get; set; } = "image/png";
        public long Version { get; set; }
    }
}
