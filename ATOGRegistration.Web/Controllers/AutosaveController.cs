using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using ATOGRegistration.Application.DTOs;
using ATOGRegistration.Http.Abstractions;
using System.Text.Json;

namespace ATOGRegistration.Web.Controllers
{
    /// <summary>
    /// AJAX relays for autosaved form answers (~/js/shared/form-autosave.js): applications, corrections and officers'
    /// report forms. JSON from /api/autosave is passed through as-is.
    /// </summary>
    [Authorize]
    public class AutosaveController : Controller
    {
        private readonly IHttpService _httpService;

        public AutosaveController(IHttpService httpService)
        {
            _httpService = httpService;
        }

        [HttpGet]
        public async Task<IActionResult> Get([FromQuery] DiscardFormAutosaveDto request)
        {
            if (!ModelState.IsValid)
                return Json(new { success = false, message = FirstModelError() });
            return Relay(await _httpService.GetAsync<JsonElement>("api/autosave?scope=" + Uri.EscapeDataString(request.Scope)));
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Save([FromBody] SaveFormAutosaveDto request)
        {
            if (!ModelState.IsValid)
                return Json(new { success = false, message = FirstModelError() });
            return Relay(await _httpService.PostAsync<JsonElement>("api/autosave/save", request));
        }

        /// <summary>
        /// Also sent with navigator.sendBeacon when the page is closed, so it accepts a posted form (token as a field)
        /// as well as JSON.
        /// </summary>
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> SaveForm([FromForm] SaveFormAutosaveDto request)
        {
            if (!ModelState.IsValid)
                return Json(new { success = false, message = FirstModelError() });
            return Relay(await _httpService.PostAsync<JsonElement>("api/autosave/save", request));
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Discard([FromBody] DiscardFormAutosaveDto request)
        {
            if (!ModelState.IsValid)
                return Json(new { success = false, message = FirstModelError() });
            return Relay(await _httpService.PostAsync<JsonElement>("api/autosave/discard", request));
        }

        private string FirstModelError() =>
            ModelState.Values.SelectMany(v => v.Errors).Select(e => e.ErrorMessage).FirstOrDefault(m => !string.IsNullOrWhiteSpace(m))
            ?? "The request is not valid.";

        private IActionResult Relay(JsonElement response) =>
            response.ValueKind == JsonValueKind.Object
                ? Json(response)
                : Json(new { success = false, message = "No response from the server." });
    }
}
