using ATOGRegistration.Application.Helpers;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using ATOGRegistration.Application.DTOs;
using ATOGRegistration.Application.Interfaces;
using ATOGRegistration.Shared.Models;
using System.Security.Claims;

namespace ATOGRegistration.Api.Controllers
{
    /// <summary>
    /// The site's branding: read by every page, before sign-in too (anonymous); changed by holders of Branding.Manage (Super Admin passes).
    /// </summary>
    [Route("api/sitebranding")]
    [ApiController]
    public class SiteBrandingController : ControllerBase
    {
        private readonly ISiteBrandingService _branding;

        public SiteBrandingController(ISiteBrandingService branding)
        {
            _branding = branding;
        }

        [HttpGet]
        [AllowAnonymous]
        public async Task<IActionResult> Get(CancellationToken cancellationToken) =>
            Ok(ApiResponseDto<SiteBrandingDto>.Ok(await _branding.GetAsync(cancellationToken)));

        [HttpGet("logo")]
        [AllowAnonymous]
        public async Task<IActionResult> Logo(CancellationToken cancellationToken)
        {
            var logo = await _branding.GetLogoAsync(cancellationToken);
            return logo == null ? NotFound() : Ok(ApiResponseDto<SiteLogoDto>.Ok(logo));
        }

        // Branding.Manage (PlatformPermissionKeys)
        [HttpPost]
        public async Task<IActionResult> Save([FromBody] SiteBrandingSaveDto request, CancellationToken cancellationToken)
        {
            var result = await _branding.SaveAsync(request, User.FindFirstValue(ClaimTypes.NameIdentifier) ?? string.Empty, cancellationToken);
            return result.IsSuccess
                ? Ok(ApiResponseDto<SiteBrandingDto>.Ok(result.Data, result.Message))
                : BadRequest(ApiResponseDto<SiteBrandingDto>.Error(result.Message ?? "The branding could not be saved."));
        }
    }
}
