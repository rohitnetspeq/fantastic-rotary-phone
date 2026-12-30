using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using ATOGRegistration.Application.DTOs;
using ATOGRegistration.Http.Abstractions;
using ATOGRegistration.Shared.Models;
using System.Text.Json;

namespace ATOGRegistration.Web.Controllers
{
    /// <summary>
    /// Choices of a jurisdiction level (District › Office › Location, Division › Range › Beat, any configured hierarchy)
    /// for the form builder's "Choices from master → Jurisdiction: …" questions (SurveyJS choicesByUrl): a plain array of
    /// { value, text }, under the answer of the question above, limited to what the form's application type offers.
    /// </summary>
    [Authorize]
    [Route("Jurisdictions")]
    public class JurisdictionChoicesController : Controller
    {
        private readonly IHttpService _httpService;

        public JurisdictionChoicesController(IHttpService httpService)
        {
            _httpService = httpService;
        }

        /// <summary>The active levels: { id, code, name, parentLevelId, path }.</summary>
        [HttpGet("Levels")]
        public async Task<IActionResult> Levels()
        {
            var response = await _httpService.GetAsync<JsonElement>("api/workflow/jurisdiction-choices/levels");
            var levels = response.ValueKind == JsonValueKind.Object && response.TryGetProperty("data", out var data) && data.ValueKind == JsonValueKind.Array
                ? data.EnumerateArray().Select(l => new
                {
                    id = l.TryGetProperty("id", out var id) && id.TryGetInt32(out var n) ? n : 0,
                    code = l.TryGetProperty("code", out var code) ? code.GetString() : null,
                    name = l.TryGetProperty("name", out var name) ? name.GetString() : null,
                    parentLevelId = l.TryGetProperty("parentLevelId", out var parent) && parent.ValueKind == JsonValueKind.Number ? parent.GetInt32() : (int?)null,
                    path = l.TryGetProperty("path", out var path) ? path.GetString() : null
                }).Where(l => !string.IsNullOrEmpty(l.code)).Cast<object>().ToList()
                : new List<object>();
            return Json(levels);
        }

        [HttpGet("Choices/{level}")]
        public async Task<IActionResult> Choices(string level, string? parent, string? parentLevel, string? formId)
        {
            var url = $"api/workflow/jurisdiction-choices/levels/{Uri.EscapeDataString(level)}?_=1"
                + Query("parent", parent) + Query("parentLevel", parentLevel) + Query("formId", formId);
            var response = await _httpService.GetAsync<ApiResponseDto<List<WorkflowOptionDto>>>(url);
            return Json(response?.Data ?? new List<WorkflowOptionDto>());
        }

        private static string Query(string name, string? value) =>
            string.IsNullOrWhiteSpace(value) ? string.Empty : $"&{name}={Uri.EscapeDataString(value.Trim())}";
    }
}
