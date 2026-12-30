using ATOGRegistration.Application.Helpers;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using ATOGRegistration.Application.DTOs;
using ATOGRegistration.Http.Abstractions;
using ATOGRegistration.Shared.Models;
using ATOGRegistration.Web.Services.Branding;
using ATOGRegistration.Web.Services.Permission;

namespace ATOGRegistration.Web.Areas.Admin.Controllers
{
    /// <summary>
    /// Branding: the site's name, department, footer and logo, shown in the sidebar, the browser title, the footer and
    /// the sign-in pages. Holders of Branding.Manage (Super Admin passes).
    /// </summary>
    [Authorize]
    [RequirePermission(PlatformPermissions.ManageBranding)]
    public class BrandingController : AdminBaseController
    {
        private const long MaxLogoBytes = 512 * 1024;
        private static readonly string[] LogoTypes = { "image/png", "image/jpeg", "image/webp", "image/svg+xml" };

        private readonly IHttpService _httpService;
        private readonly IBrandingProvider _branding;

        public BrandingController(IHttpService httpService, IBrandingProvider branding)
        {
            _httpService = httpService;
            _branding = branding;
        }

        [HttpGet]
        public async Task<IActionResult> Index()
        {
            _branding.Invalidate();
            var current = await _branding.GetAsync();
            ViewData["Branding"] = current;
            return View(new SiteBrandingSaveDto
            {
                ShortName = current.ShortName,
                Tagline = current.Tagline,
                FullName = current.FullName,
                DepartmentName = current.DepartmentName,
                LoginDescription = current.LoginDescription,
                BrowserTitle = current.BrowserTitle,
                FooterText = current.FooterText,
                LogoInitials = current.LogoInitials
            });
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Index(SiteBrandingSaveDto model, IFormFile? logo)
        {
            if (logo is { Length: > 0 })
            {
                if (logo.Length > MaxLogoBytes)
                    ModelState.AddModelError("logo", "The logo must be at most 512 KB.");
                else if (!LogoTypes.Contains(logo.ContentType, StringComparer.OrdinalIgnoreCase))
                    ModelState.AddModelError("logo", "The logo must be a PNG, JPG, WebP or SVG image.");
            }
            if (!ModelState.IsValid)
            {
                ViewData["Branding"] = await _branding.GetAsync();
                return View(model);
            }

            if (logo is { Length: > 0 } && !model.RemoveLogo)
            {
                using var stream = new MemoryStream();
                await logo.CopyToAsync(stream);
                model.LogoBase64 = Convert.ToBase64String(stream.ToArray());
                model.LogoContentType = logo.ContentType;
            }

            var response = await _httpService.PostAsync<ApiResponseDto<SiteBrandingDto>>("api/sitebranding", model);
            if (response is not { Success: true })
            {
                ModelState.AddModelError(string.Empty, response?.Message ?? "The branding could not be saved.");
                ViewData["Branding"] = await _branding.GetAsync();
                return View(model);
            }

            _branding.Invalidate();
            TempData["Success"] = "Branding saved. Every page now shows it.";
            return RedirectToAction(nameof(Index));
        }
    }
}
