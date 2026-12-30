using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using ATOGRegistration.Application.Helpers;
using ATOGRegistration.Web.Models.CMS;
using ATOGRegistration.Web.Services.CMS;

namespace ATOGRegistration.Web.Areas.Admin.Controllers
{
    [Authorize(Roles = AppRoles.SuperAdmin)]
    public class WebsitePoliciesController : AdminBaseController
    {
        private readonly WebsitePolicyClient _client;
        public WebsitePoliciesController(WebsitePolicyClient client) => _client = client;

        [HttpGet]
        [ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
        public async Task<IActionResult> Index(CancellationToken cancellationToken) => View(await _client.ListAsync(cancellationToken));

        [HttpGet]
        public IActionResult Create() => View("Edit", new WebsitePolicyEditModel());

        [HttpGet]
        [ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
        public async Task<IActionResult> Edit(string key, CancellationToken cancellationToken)
        {
            if (string.IsNullOrWhiteSpace(key)) return NotFound();
            var draft = await _client.DraftAsync(key, cancellationToken);
            if (draft == null) return NotFound();
            return View(new WebsitePolicyEditModel
            {
                Key = draft.Key, Title = draft.Title, Html = draft.Html,
                Version = draft.Version, IsPublished = draft.IsPublished
            });
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Edit(WebsitePolicyEditModel model, CancellationToken cancellationToken)
        {
            if (!ModelState.IsValid) return View(model);
            try
            {
                if (string.IsNullOrEmpty(model.Key))
                    model.Key = (await _client.CreateAsync(model, cancellationToken)).Key;
                else
                    await _client.SaveAsync(model, cancellationToken);
                TempData["Success"] = "Draft saved. Preview it before publishing.";
                return RedirectToAction(nameof(Edit), new { key = model.Key });
            }
            catch (InvalidOperationException ex) { ModelState.AddModelError(string.Empty, ex.Message); return View(model); }
        }

        [HttpGet]
        public async Task<IActionResult> Preview(string key, CancellationToken cancellationToken)
        {
            if (string.IsNullOrWhiteSpace(key)) return NotFound();
            var draft = await _client.DraftAsync(key, cancellationToken);
            if (draft == null) return NotFound();
            Response.Headers.CacheControl = "no-store";
            return View(draft);
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Publish(string key, string version, CancellationToken cancellationToken)
        {
            if (string.IsNullOrWhiteSpace(key)) return NotFound();
            try
            {
                await _client.PublishAsync(key, version, cancellationToken);
                TempData["Success"] = "Policy published.";
            }
            catch (InvalidOperationException ex) { TempData["Error"] = ex.Message; }
            return RedirectToAction(nameof(Edit), new { key });
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Delete(string key, string version, CancellationToken cancellationToken)
        {
            if (string.IsNullOrWhiteSpace(key) || string.IsNullOrWhiteSpace(version)) return BadRequest();
            try
            {
                await _client.DeleteAsync(key, version, cancellationToken);
                TempData["Success"] = "Policy deleted.";
            }
            catch (InvalidOperationException ex) { TempData["Error"] = ex.Message; }
            return RedirectToAction(nameof(Index));
        }
    }
}
