using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using ATOGRegistration.Application.DTOs;
using ATOGRegistration.Http.Abstractions;
using ATOGRegistration.Shared.Models;
using ATOGRegistration.Web.Models.Certificates;
using System.Text.Json;

namespace ATOGRegistration.Web.Areas.Admin.Controllers
{
    /// <summary>
    /// Licences page: the licence / certificate rules of each application type (numbering, when recorded, validity,
    /// renewal, reminders), the other documents services issue, the designed templates, and the registers of licences
    /// and documents issued. AJAX relays to /api/licences/*, passed through as-is (the template preview is made safe here).
    /// </summary>
    [Authorize]
    public class LicencesController : AdminBaseController
    {
        private readonly IHttpService _httpService;

        public LicencesController(IHttpService httpService)
        {
            _httpService = httpService;
        }

        public IActionResult Index() => View();

        [HttpGet]
        public Task<IActionResult> Services() => RelayGet("api/workflow/services/list");

        /// <summary>Forms to choose a renewal form from.</summary>
        [HttpGet]
        public Task<IActionResult> Forms() => RelayGet("api/formbuilder/active");

        [HttpGet]
        public Task<IActionResult> Rules() => RelayGet("api/licences/settings");

        [HttpPost]
        [ValidateAntiForgeryToken]
        public Task<IActionResult> SaveRules([FromBody] JsonElement request) => RelayPost("api/licences/settings/save", request);

        [HttpPost]
        [ValidateAntiForgeryToken]
        public Task<IActionResult> Register([FromBody] JsonElement query) => RelayPost("api/licences/list", query);

        [HttpPost]
        [ValidateAntiForgeryToken]
        public Task<IActionResult> Revoke(Guid id, [FromBody] JsonElement request) => RelayPost($"api/licences/{id}/revoke", request);

        /// <summary>Every version of a licence, with its carried values.</summary>
        [HttpGet]
        public Task<IActionResult> History(Guid id) => RelayGet($"api/licences/{id}/history");

        // ------------------------------------------------------------------ documents and templates

        /// <summary>A form's questions (the template editor's field list).</summary>
        [HttpGet]
        public Task<IActionResult> FormFields(string formId) => RelayGet($"api/workflow/lookups/forms/{Uri.EscapeDataString(formId ?? string.Empty)}/fields");

        [HttpGet]
        public Task<IActionResult> Templates() => RelayGet("api/licences/templates");

        [HttpPost]
        [ValidateAntiForgeryToken]
        public Task<IActionResult> SaveTemplate([FromBody] JsonElement request) => RelayPost("api/licences/templates/save", request);

        /// <summary>The unsaved template with an application's details, made safe like a real document (QR code of a sample number).</summary>
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> PreviewTemplate([FromBody] TemplatePreviewRequestDto request)
        {
            if (!ModelState.IsValid)
                return Json(new { success = false, message = "Write the template first." });
            var response = await _httpService.PostAsync<ApiResponseDto<LicenceDocumentDto>>("api/licences/templates/preview", request);
            if (response is not { Success: true, Data: { } preview })
                return Json(new { success = false, message = response?.Message ?? "The template could not be shown." });
            var verifyUrl = Url.Action("Licence", "Verify", new { area = "", number = preview.LicenceNumber }, Request.Scheme) ?? string.Empty;
            var model = new LicenceDocumentModel(preview, verifyUrl, forPdf: false);
            return Json(new
            {
                success = true,
                data = new { html = DocumentTemplateHtml.Page(preview.RenderedHtml ?? string.Empty, model.QrImage(), verifyUrl), css = DocumentTemplateHtml.Css(preview.RenderedCss) }
            });
        }

        [HttpGet]
        public Task<IActionResult> DocumentTypes(string? serviceCode) =>
            RelayGet("api/licences/document-types" + (string.IsNullOrWhiteSpace(serviceCode) ? "" : "?serviceCode=" + Uri.EscapeDataString(serviceCode)));

        [HttpPost]
        [ValidateAntiForgeryToken]
        public Task<IActionResult> SaveDocumentType([FromBody] JsonElement request) => RelayPost("api/licences/document-types/save", request);

        [HttpPost]
        [ValidateAntiForgeryToken]
        public Task<IActionResult> Documents([FromBody] JsonElement query) => RelayPost("api/licences/documents/list", query);

        [HttpPost]
        [ValidateAntiForgeryToken]
        public Task<IActionResult> RevokeDocument(Guid id, [FromBody] JsonElement request) => RelayPost($"api/licences/documents/{id}/revoke", request);

        private async Task<IActionResult> RelayGet(string url) =>
            Relay(await _httpService.GetAsync<JsonElement>(url));

        /// <summary>Every POST relay checks ModelState (binding of the body and route values) before calling the API.</summary>
        private async Task<IActionResult> RelayPost(string url, object payload)
        {
            if (!ModelState.IsValid)
                return Json(new
                {
                    success = false,
                    message = ModelState.Values.SelectMany(v => v.Errors).Select(e => e.ErrorMessage).FirstOrDefault(m => !string.IsNullOrWhiteSpace(m))
                        ?? "The request is not valid."
                });
            return Relay(await _httpService.PostAsync<JsonElement>(url, payload));
        }

        /// <summary>The API always answers with { success, message, data }; an empty body becomes a generic error.</summary>
        private IActionResult Relay(JsonElement response) =>
            response.ValueKind == JsonValueKind.Object
                ? Json(response)
                : Json(new { success = false, message = "No response from the server." });
    }
}
