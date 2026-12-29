using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using System.Text.Json;
using ATOGRegistration.Application.Helpers;
using ATOGRegistration.Web.Models.CMS;
using ATOGRegistration.Web.Services.CMS;

namespace ATOGRegistration.Web.Areas.Admin.Controllers
{
    [Authorize(Roles = AppRoles.SuperAdmin)]
    public class LandingSectionsController : AdminBaseController
    {
        private readonly LandingSectionClient _client;
        public LandingSectionsController(LandingSectionClient client) => _client = client;

        [HttpGet]
        [ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
        public async Task<IActionResult> Index(CancellationToken cancellationToken) =>
            View(await _client.ListAsync(cancellationToken));

        [HttpGet]
        public IActionResult Create()
        {
            var model = new LandingSectionEditModel
            {
                Layout = LandingLayouts.Cards,
                ShowInNavigation = true,
                DesiredOrder = 0
            };
            return View("Edit", model);
        }

        [HttpGet]
        [ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
        public async Task<IActionResult> Edit(string key, CancellationToken cancellationToken)
        {
            if (string.IsNullOrWhiteSpace(key)) return NotFound();
            var section = await _client.DraftAsync(key, cancellationToken);
            if (section == null) return NotFound();
            return View(new LandingSectionEditModel
            {
                Key = section.Key,
                Title = section.Draft.Title,
                Subtitle = section.Draft.Subtitle,
                Eyebrow = section.Draft.Eyebrow,
                Layout = section.Draft.Layout,
                Content = section.Draft.Content,
                DetailPages = section.Draft.DetailPages,
                ContentJson = JsonSerializer.Serialize(section.Draft.Content, new JsonSerializerOptions { WriteIndented = true }),
                DetailPagesJson = JsonSerializer.Serialize(section.Draft.DetailPages, new JsonSerializerOptions { WriteIndented = true }),
                ShowInNavigation = section.Draft.ShowInNavigation,
                NavigationLabel = section.Draft.NavigationLabel,
                DesiredOrder = section.Draft.DesiredOrder,
                Version = section.Version,
                IsPublished = section.IsPublished,
                IsRequired = section.IsRequired
            });
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Edit(LandingSectionEditModel model, CancellationToken cancellationToken)
        {
            if (!ModelState.IsValid) return View(model);
            try
            {
                model.Content = JsonSerializer.Deserialize<LandingContentModel>(model.ContentJson) ?? new LandingContentModel();
                model.DetailPages = JsonSerializer.Deserialize<List<LandingDetailPageModel>>(model.DetailPagesJson) ?? new List<LandingDetailPageModel>();
            }
            catch (JsonException ex)
            {
                ModelState.AddModelError(string.Empty, "The content or detail-pages JSON is invalid: " + ex.Message);
                return View(model);
            }
            try
            {
                var key = model.Key;
                if (string.IsNullOrEmpty(key))
                {
                    var created = await _client.CreateAsync(model, cancellationToken);
                    key = created.Key;
                }
                else
                {
                    await _client.SaveAsync(model, cancellationToken);
                }
                TempData["Success"] = "Landing section draft saved.";
                return RedirectToAction(nameof(Edit), new { key });
            }
            catch (InvalidOperationException ex) { ModelState.AddModelError(string.Empty, ex.Message); return View(model); }
            catch (ArgumentException ex) { ModelState.AddModelError(string.Empty, ex.Message); return View(model); }
        }

        [HttpGet]
        [ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
        public async Task<IActionResult> Preview(string key, CancellationToken cancellationToken)
        {
            if (string.IsNullOrWhiteSpace(key)) return NotFound();
            var section = await _client.DraftAsync(key, cancellationToken);
            if (section == null) return NotFound();
            var draft = section.Draft;
            return View(new PublishedLandingSection(section.Key, draft.DesiredOrder, draft.Title, draft.Subtitle, draft.Eyebrow,
                draft.Layout, draft.Content, draft.ShowInNavigation, draft.NavigationLabel, draft.DetailPages));
        }

        [HttpGet]
        [ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
        public async Task<IActionResult> PreviewDetail(string key, string pageKey, CancellationToken cancellationToken)
        {
            if (string.IsNullOrWhiteSpace(key) || string.IsNullOrWhiteSpace(pageKey)) return NotFound();
            var section = await _client.DraftAsync(key, cancellationToken);
            var page = section?.Draft.DetailPages.SingleOrDefault(x => x.Key == pageKey);
            if (page == null) return NotFound();
            ViewData["SectionKey"] = key;
            return View(page);
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        [RequestSizeLimit(10 * 1024 * 1024 + 65536)]
        public async Task<IActionResult> UploadInline(string key, IFormFile? file, CancellationToken cancellationToken)
        {
            if (string.IsNullOrWhiteSpace(key) || file == null) return BadRequest(new { message = "Choose a file and save the section first." });
            try
            {
                var asset = await _client.UploadAsync(key, file, cancellationToken);
                if (asset == null) return BadRequest(new { message = "The resource file could not be uploaded." });
                return Json(new { key = asset.Key, fileName = asset.FileName, length = asset.Length });
            }
            catch (InvalidOperationException ex) { return BadRequest(new { message = ex.Message }); }
        }

        [HttpGet]
        [ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
        public async Task<IActionResult> DraftAssetInfo(string key, string assetKey, CancellationToken cancellationToken)
        {
            if (string.IsNullOrWhiteSpace(key) || string.IsNullOrWhiteSpace(assetKey)) return NotFound();
            try
            {
                var asset = await _client.DraftAssetInfoAsync(key, assetKey, cancellationToken);
                if (asset == null) return NotFound();
                return Json(new { key = asset.Key, fileName = asset.FileName, length = asset.Length, canPreview = asset.CanPreview });
            }
            catch (InvalidOperationException ex) { return BadRequest(new { message = ex.Message }); }
        }

        [HttpGet]
        [ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
        public async Task<IActionResult> DraftAssetFile(string key, string assetKey, bool preview, CancellationToken cancellationToken)
        {
            if (string.IsNullOrWhiteSpace(key) || string.IsNullOrWhiteSpace(assetKey)) return NotFound();
            var file = await _client.DownloadDraftAssetAsync(key, assetKey, cancellationToken);
            if (file == null) return NotFound();
            Response.Headers["X-Content-Type-Options"] = "nosniff";
            // Only known PDF/raster-image types may be displayed inline. Office documents are downloaded.
            if (preview && file.ContentType is ("application/pdf" or "image/jpeg" or "image/png" or "image/gif" or "image/bmp" or "image/webp"))
                return File(file.FileStream, file.ContentType);
            return File(file.FileStream, "application/octet-stream", file.FileName);
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Publish(string key, string version, CancellationToken cancellationToken)
        {
            try { await _client.PublishAsync(key, version, cancellationToken); TempData["Success"] = "Landing section published."; }
            catch (InvalidOperationException ex) { TempData["Error"] = ex.Message; }
            return RedirectToAction(nameof(Edit), new { key });
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Delete(string key, string version, CancellationToken cancellationToken)
        {
            try { await _client.DeleteAsync(key, version, cancellationToken); TempData["Success"] = "Landing section deleted."; }
            catch (InvalidOperationException ex) { TempData["Error"] = ex.Message; }
            return RedirectToAction(nameof(Index));
        }
    }
}
