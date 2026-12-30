using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using ATOGRegistration.Web.Services.Branding;

namespace ATOGRegistration.Web.Controllers
{
    /// <summary>The site's logo (Admin → Branding), for every page and the sign-in page (anonymous).</summary>
    [AllowAnonymous]
    public class BrandingController : Controller
    {
        private readonly IBrandingProvider _branding;

        public BrandingController(IBrandingProvider branding)
        {
            _branding = branding;
        }

        /// <summary>The address carries the branding's version (?v=), so the browser may keep it for a long time.</summary>
        [HttpGet]
        [ResponseCache(Duration = 86400, Location = ResponseCacheLocation.Any)]
        public async Task<IActionResult> Logo()
        {
            var logo = await _branding.GetLogoAsync();
            if (logo == null)
                return NotFound();

            Response.Headers["X-Content-Type-Options"] = "nosniff";
            // An SVG opened on its own runs no script
            if (logo.ContentType == "image/svg+xml")
                Response.Headers["Content-Security-Policy"] = "default-src 'none'; style-src 'unsafe-inline'; img-src data:";
            return File(logo.Content, logo.ContentType);
        }
    }
}
