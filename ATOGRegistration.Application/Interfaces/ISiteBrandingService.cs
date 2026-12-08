using ATOGRegistration.Application.DTOs;
using ATOGRegistration.Shared.Models;

namespace ATOGRegistration.Application.Interfaces
{
    /// <summary>The site's name, department, footer and logo, set by the ATOGRegistration SuperAdmin (Admin → Branding).</summary>
    public interface ISiteBrandingService
    {
        Task<SiteBrandingDto> GetAsync(CancellationToken cancellationToken = default);

        /// <summary>The uploaded logo, or null when there is none.</summary>
        Task<SiteLogoDto?> GetLogoAsync(CancellationToken cancellationToken = default);

        Task<Result<SiteBrandingDto>> SaveAsync(SiteBrandingSaveDto request, string userId, CancellationToken cancellationToken = default);
    }
}
