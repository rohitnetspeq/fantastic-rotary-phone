using Microsoft.AspNetCore.Mvc;
using ATOGRegistration.Web.Services.CMS;

namespace ATOGRegistration.Web.Controllers
{
    public class PoliciesController : Controller
    {
        private readonly WebsitePolicyClient _client;
        public PoliciesController(WebsitePolicyClient client) => _client = client;

        [HttpGet]
        public async Task<IActionResult> Index(string key, CancellationToken cancellationToken)
        {
            var policies = await _client.PublishedAsync(cancellationToken);
            var policy = policies.FirstOrDefault(x => string.Equals(x.Key, key, StringComparison.Ordinal));
            return policy == null ? NotFound() : View(policy);
        }
    }
}
