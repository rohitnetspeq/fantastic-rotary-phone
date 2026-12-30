using Microsoft.AspNetCore.Mvc;
using ATOGRegistration.Web.Services.CMS;

namespace ATOGRegistration.Web.Controllers
{
    public class LandingController : Controller
    {
        private readonly LandingSectionClient _sections;
        public LandingController(LandingSectionClient sections) => _sections = sections;

        [HttpGet("landing-assets/{key}")]
        public async Task<IActionResult> Asset(string key, CancellationToken cancellationToken)
        {
            var file = await _sections.DownloadAsync(key, cancellationToken);
            if (file == null) return NotFound();
            return File(file.FileStream, file.ContentType, file.FileName);
        }

        [HttpGet("landing/{sectionKey}/{pageKey}")]
        public async Task<IActionResult> Detail(string sectionKey, string pageKey, CancellationToken cancellationToken)
        {
            var section = (await _sections.PublishedAsync(cancellationToken)).SingleOrDefault(x => x.Key == sectionKey);
            var page = section?.DetailPages.SingleOrDefault(x => x.Key == pageKey);
            if (page == null)
            {
                Response.StatusCode = 404;
                return View("DetailNotFound");
            }
            ViewData["Title"] = page.Title;
            return View("Detail", page);
        }
    }
}
