using Microsoft.AspNetCore.Mvc;
using ATOGRegistration.Web.Services.CMS;

namespace ATOGRegistration.Web.ViewComponents
{
    public class WebsitePolicyLinksViewComponent : ViewComponent
    {
        private readonly WebsitePolicyClient _client;
        private readonly ILogger<WebsitePolicyLinksViewComponent> _logger;
        public WebsitePolicyLinksViewComponent(WebsitePolicyClient client, ILogger<WebsitePolicyLinksViewComponent> logger)
        {
            _client = client;
            _logger = logger;
        }

        public async Task<IViewComponentResult> InvokeAsync()
        {
            try
            {
                var policies = await _client.PublishedAsync(HttpContext.RequestAborted);
                return View(policies);
            }
            catch (Exception ex) when (ex is HttpRequestException or InvalidOperationException or System.Text.Json.JsonException)
            {
                _logger.LogError(ex, "Unable to load published website policies.");
                return View("Unavailable");
            }
        }
    }
}
