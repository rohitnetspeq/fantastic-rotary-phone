using Microsoft.AspNetCore.Mvc;
using ATOGRegistration.Application.DTOs;
using ATOGRegistration.Shared.Models;
using System.Text.Json;

namespace ATOGRegistration.Web.Areas.Admin.Controllers
{
    /// <summary>
    /// The workflow admin dialogs as partial forms with unobtrusive validation: GET returns the form, POST binds the
    /// DTO, checks ModelState and relays to /api/workflow/*; it answers { success, message, data } or the form again
    /// with its errors (API rule failures go to the form's summary).
    /// </summary>
    public partial class WorkflowsController
    {
        // ------------------------------------------------------------------ new workflow

        [HttpGet]
        public IActionResult CreateForm() => PartialView("_pvWorkflowCreateForm", new WorkflowCreateFormDto());

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Create(WorkflowCreateFormDto model)
        {
            model.Code = model.Code?.Trim().ToUpperInvariant() ?? string.Empty;
            if (ModelState.IsValid)
            {
                var result = await _httpService.PostAsync<ApiResponseDto<JsonElement>>("api/workflow/definitions/create", model);
                if (result is { Success: true })
                    return Json(new { success = true, message = result.Message ?? "Workflow created.", data = result.Data });
                ModelState.AddModelError(string.Empty, result?.Message ?? "The workflow could not be created.");
            }
            return PartialView("_pvWorkflowCreateForm", model);
        }

        // ------------------------------------------------------------------ application types

        [HttpGet]
        public async Task<IActionResult> ServiceForm(Guid? id)
        {
            var model = new WorkflowServiceFormDto();
            if (id != null)
            {
                var services = await _httpService.GetAsync<ApiResponseDto<List<WorkflowServiceFormDto>>>("api/workflow/services/list");
                var found = services?.Data?.FirstOrDefault(s => s.Id == id);
                if (found == null)
                    return Json(new { success = false, message = services?.Message ?? "The application type was not found." });
                model = found;
            }
            return await ServiceFormView(model, loadOffered: true);
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> SaveService(WorkflowServiceFormDto model)
        {
            model.Code = model.Code?.Trim().ToUpperInvariant() ?? string.Empty;
            if (model.DistrictWorkflows.GroupBy(d => d.DistrictID).Any(g => g.Count() > 1))
                ModelState.AddModelError(string.Empty, "Each district can follow only one workflow.");

            if (ModelState.IsValid)
            {
                var url = model.Id == null ? "api/workflow/services/create" : $"api/workflow/services/{model.Id}/update";
                var result = await _httpService.PostAsync<ApiResponseDto<JsonElement>>(url, model);
                if (result is { Success: true })
                {
                    // The jurisdiction values it offers are kept apart from the application type itself
                    var serviceId = model.Id
                        ?? (result.Data.ValueKind == JsonValueKind.Object && result.Data.TryGetProperty("id", out var id) && id.TryGetGuid(out var created) ? created : (Guid?)null);
                    if (serviceId != null)
                    {
                        var offered = await _httpService.PostAsync<ApiResponseDto<JsonElement>>(
                            $"api/workflow/jurisdictions/services/{serviceId}/offered/save", new { valueIds = model.OfferedValueIds.Distinct().ToList() });
                        if (offered is not { Success: true })
                            return Json(new { success = true, message = "Application type saved, but the values it offers were not: " + (offered?.Message ?? "the server could not be reached.") });
                    }
                    return Json(new { success = true, message = result.Message ?? "Application type saved." });
                }
                ModelState.AddModelError(string.Empty, result?.Message ?? "The application type could not be saved.");
            }
            return await ServiceFormView(model);
        }

        /// <summary>
        /// The dialog. With <paramref name="loadOffered"/> the values the type offers come from the server (opening it);
        /// otherwise the posted ticks are shown again (a failed save).
        /// </summary>
        private async Task<IActionResult> ServiceFormView(WorkflowServiceFormDto model, bool loadOffered = false)
        {
            ViewData["Forms"] = await OptionsAsync("api/workflow/lookups/forms");
            ViewData["Workflows"] = await WorkflowOptionsAsync();
            ViewData["Districts"] = await OptionsAsync("api/workflow/directory/zones?level=1");

            // Values offered: every level's values (an empty Guid lists them with none ticked)
            var offered = await _httpService.GetAsync<ApiResponseDto<WorkflowOfferedValuesOption>>(
                $"api/workflow/jurisdictions/services/{model.Id ?? Guid.Empty}/offered");
            var offeredLevels = offered?.Data?.Levels.Where(l => l.Values.Count > 0).ToList() ?? new List<WorkflowOfferedLevelOption>();
            if (loadOffered)
                model.OfferedValueIds = offeredLevels.SelectMany(l => l.Values).Where(v => v.Offered).Select(v => v.Id).ToList();
            ViewData["OfferedLevels"] = offeredLevels;

            // Routing map: one question per jurisdiction level (Value = level code, Text = its path, e.g. "Division › Range")
            var levels = await _httpService.GetAsync<JsonElement>("api/workflow/jurisdictions/levels");
            ViewData["JurisdictionLevels"] = levels.ValueKind == JsonValueKind.Object && levels.TryGetProperty("data", out var levelList) && levelList.ValueKind == JsonValueKind.Array
                ? levelList.EnumerateArray()
                    .Where(l => !l.TryGetProperty("isActive", out var active) || active.ValueKind != JsonValueKind.False)
                    .Select(l => new WorkflowOptionDto
                    {
                        Value = l.TryGetProperty("code", out var code) ? code.GetString() ?? string.Empty : string.Empty,
                        Text = l.TryGetProperty("path", out var path) ? path.GetString() ?? string.Empty : string.Empty
                    })
                    .Where(o => o.Value.Length > 0)
                    .ToList()
                : new List<WorkflowOptionDto>();
            return PartialView("_pvServiceForm", model);
        }

        // ------------------------------------------------------------------ statuses

        [HttpGet]
        public async Task<IActionResult> StatusForm(int? id, Guid? serviceId)
        {
            var statuses = await _httpService.GetAsync<ApiResponseDto<List<WorkflowStatusFormDto>>>("api/workflow/statuses/list");
            var model = new WorkflowStatusFormDto { ServiceId = serviceId };
            if (id != null)
            {
                var found = statuses?.Data?.FirstOrDefault(s => s.Id == id);
                if (found == null)
                    return Json(new { success = false, message = statuses?.Message ?? "The status was not found." });
                model = found;
            }
            return await StatusFormView(model);
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> SaveStatus(WorkflowStatusFormDto model)
        {
            if (ModelState.IsValid)
            {
                var result = await _httpService.PostAsync<ApiResponseDto<JsonElement>>("api/workflow/statuses/save", model);
                if (result is { Success: true })
                    return Json(new { success = true, message = result.Message ?? "Status saved." });
                ModelState.AddModelError(string.Empty, result?.Message ?? "The status could not be saved.");
            }
            return await StatusFormView(model);
        }

        private async Task<IActionResult> StatusFormView(WorkflowStatusFormDto model)
        {
            // The built-in statuses are the workflow statuses a custom status can stand for
            var statuses = await _httpService.GetAsync<JsonElement>("api/workflow/statuses/list");
            ViewData["Categories"] = Items(statuses)
                .Where(s => s.TryGetProperty("isSystem", out var system) && system.GetBoolean())
                .Select(s => new WorkflowOptionDto { Value = Text(s, "category"), Text = Text(s, "categoryName") })
                .ToList();
            ViewData["Services"] = Items(await _httpService.GetAsync<JsonElement>("api/workflow/services/list"))
                .Select(s => new WorkflowOptionDto { Value = Text(s, "id"), Text = Text(s, "name") })
                .ToList();
            return PartialView("_pvStatusForm", model);
        }

        // ------------------------------------------------------------------ users and roles kept by the workflow

        [HttpGet]
        public async Task<IActionResult> DirectoryUserForm(string? userId)
        {
            var model = new WorkflowUserFormDto();
            if (!string.IsNullOrEmpty(userId))
            {
                var user = await _httpService.GetAsync<ApiResponseDto<WorkflowUserFormDto>>($"api/workflow/directory/users/{Uri.EscapeDataString(userId)}");
                if (user is not { Success: true } || user.Data == null)
                    return Json(new { success = false, message = user?.Message ?? "The user was not found." });
                model = user.Data;
                model.IsNew = false;
            }
            return PartialView("_pvDirectoryUserForm", model);
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> SaveDirectoryUser(WorkflowUserFormDto model)
        {
            model.UserId = model.UserId?.Trim() ?? string.Empty;
            if (ModelState.IsValid)
            {
                var result = await _httpService.PostAsync<ApiResponseDto<JsonElement>>("api/workflow/directory/users/save", model);
                if (result is { Success: true })
                    return Json(new { success = true, message = result.Message ?? "User saved.", data = new { userId = model.UserId } });
                ModelState.AddModelError(string.Empty, result?.Message ?? "The user could not be saved.");
            }
            return PartialView("_pvDirectoryUserForm", model);
        }

        [HttpGet]
        public async Task<IActionResult> DirectoryRoleForm(int? id)
        {
            var model = new WorkflowRoleFormDto();
            if (id != null)
            {
                var roles = await _httpService.GetAsync<ApiResponseDto<List<WorkflowRoleFormDto>>>("api/workflow/directory/roles");
                var found = roles?.Data?.FirstOrDefault(r => r.Id == id);
                if (found == null)
                    return Json(new { success = false, message = roles?.Message ?? "The role was not found." });
                model = found;
            }
            return PartialView("_pvDirectoryRoleForm", model);
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> SaveDirectoryRole(WorkflowRoleFormDto model)
        {
            if (ModelState.IsValid)
            {
                var result = await _httpService.PostAsync<ApiResponseDto<JsonElement>>("api/workflow/directory/roles/save", model);
                if (result is { Success: true })
                    return Json(new { success = true, message = result.Message ?? "Role saved." });
                ModelState.AddModelError(string.Empty, result?.Message ?? "The role could not be saved.");
            }
            return PartialView("_pvDirectoryRoleForm", model);
        }

        // ------------------------------------------------------------------ option helpers

        private async Task<List<WorkflowOptionDto>> OptionsAsync(string url) =>
            (await _httpService.GetAsync<ApiResponseDto<List<WorkflowOptionDto>>>(url))?.Data ?? new List<WorkflowOptionDto>();

        /// <summary>One option per workflow code (latest version's name).</summary>
        private async Task<List<WorkflowOptionDto>> WorkflowOptionsAsync() =>
            Items(await _httpService.GetAsync<JsonElement>("api/workflow/definitions/list"))
                .Select(d => new WorkflowOptionDto { Value = Text(d, "code"), Text = $"{Text(d, "name")} ({Text(d, "code")})" })
                .Where(o => o.Value.Length > 0)
                .GroupBy(o => o.Value)
                .Select(g => g.First())
                .OrderBy(o => o.Text)
                .ToList();

        private static IEnumerable<JsonElement> Items(JsonElement response) =>
            response.ValueKind == JsonValueKind.Object && response.TryGetProperty("data", out var data) && data.ValueKind == JsonValueKind.Array
                ? data.EnumerateArray()
                : Enumerable.Empty<JsonElement>();

        private static string Text(JsonElement item, string name) =>
            item.TryGetProperty(name, out var value)
                ? value.ValueKind == JsonValueKind.String ? value.GetString() ?? string.Empty : value.ToString()
                : string.Empty;
    }
}
