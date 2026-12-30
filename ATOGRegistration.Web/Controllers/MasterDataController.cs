using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using ATOGRegistration.Http.Abstractions;
using System.Text.Json;

namespace ATOGRegistration.Web.Controllers
{
    /// <summary>
    /// Masters → My lists: the master lists the signed-in user keeps (set by administrators on Admin → Masters → Master
    /// lists) and their AJAX relays to /api/my-masterlists. The API decides which lists and items each user keeps.
    /// </summary>
    [Authorize]
    public class MasterDataController : Controller
    {
        private readonly IHttpService _httpService;

        public MasterDataController(IHttpService httpService)
        {
            _httpService = httpService;
        }

        public IActionResult Index() => View();

        [HttpGet]
        public Task<IActionResult> Lists() => RelayGet("api/my-masterlists");

        [HttpPost]
        [ValidateAntiForgeryToken]
        public Task<IActionResult> Items([FromBody] JsonElement query) => RelayPost("api/my-masterlists/items", query);

        [HttpPost]
        [ValidateAntiForgeryToken]
        public Task<IActionResult> SaveItem([FromBody] JsonElement request) => RelayPost("api/my-masterlists/items/save", request);

        [HttpPost]
        [ValidateAntiForgeryToken]
        public Task<IActionResult> ImportItems([FromBody] JsonElement request) => RelayPost("api/my-masterlists/items/import", request);

        [HttpPost]
        [ValidateAntiForgeryToken]
        public Task<IActionResult> ExportItems([FromBody] JsonElement query) => RelayPost("api/my-masterlists/items/export", query);

        [HttpPost]
        [ValidateAntiForgeryToken]
        public Task<IActionResult> LevelItems([FromBody] JsonElement query) => RelayPost("api/my-masterlists/levels/items", query);

        private async Task<IActionResult> RelayGet(string url)
        {
            var response = await _httpService.GetAsync<JsonElement>(url);
            return response.ValueKind == JsonValueKind.Object ? Json(response) : Json(new { success = false, message = "No response from the server." });
        }

        /// <summary>Every POST relay checks ModelState (binding of the body) before calling the API.</summary>
        private async Task<IActionResult> RelayPost(string url, object payload)
        {
            if (!ModelState.IsValid)
                return Json(new
                {
                    success = false,
                    message = ModelState.Values.SelectMany(v => v.Errors).Select(e => e.ErrorMessage).FirstOrDefault(m => !string.IsNullOrWhiteSpace(m)) ?? "The request is not valid."
                });
            var response = await _httpService.PostAsync<JsonElement>(url, payload);
            return response.ValueKind == JsonValueKind.Object ? Json(response) : Json(new { success = false, message = "No response from the server." });
        }
    }
}
