using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using ATOGRegistration.Http.Abstractions;
using System.Text.Json;

namespace ATOGRegistration.Web.Areas.Admin.Controllers
{
    /// <summary>
    /// Workflow designer pages plus thin AJAX endpoints that relay JSON to /api/workflow/*.
    /// Responses are passed through as-is (JsonElement), so the Web project needs no reference to ATOGRegistration.Workflow.
    /// </summary>
    [Authorize]
    public partial class WorkflowsController : AdminBaseController
    {
        private readonly IHttpService _httpService;

        public WorkflowsController(IHttpService httpService)
        {
            _httpService = httpService;
        }

        // ------------------------------------------------------------------ pages

        public IActionResult Index() => View();

        /// <summary>Workflows and services lists (partial, loaded by AJAX).</summary>
        public async Task<IActionResult> List()
        {
            var definitions = await _httpService.GetAsync<JsonElement>("api/workflow/definitions/list");
            var services = await _httpService.GetAsync<JsonElement>("api/workflow/services/list");
            ViewData["Services"] = services;
            return PartialView("_pvWorkflowList", definitions);
        }

        /// <summary>Canvas designer. With subjectId it opens read-only, highlighting that application's path.</summary>
        public IActionResult Designer(Guid id, string? subjectId)
        {
            ViewData["DefinitionId"] = id;
            ViewData["SubjectId"] = subjectId;
            return View();
        }

        /// <summary>Moves applications on older versions of a workflow to its latest published version.</summary>
        public IActionResult Upgrade(string code)
        {
            ViewData["Code"] = code;
            return View();
        }

        /// <summary>Wizard that moves a service's existing applications onto its workflow.</summary>
        public IActionResult Migrate(Guid serviceId)
        {
            ViewData["ServiceId"] = serviceId;
            return View();
        }

        /// <summary>Statuses shown to users: built-in, shared and per service.</summary>
        public IActionResult Statuses() => View();

        /// <summary>Users and roles the workflow assigns work to, and the sign-on sync.</summary>
        public IActionResult Directory() => View();

        /// <summary>Report forms officers fill at workflow steps, and the roles mapped to fill them.</summary>
        public IActionResult ReportForms() => View();

        // ------------------------------------------------------------------ definitions

        [HttpGet]
        public Task<IActionResult> Definition(Guid id) => RelayGet($"api/workflow/definitions/{id}");

        [HttpGet]
        public Task<IActionResult> Versions(string code) => RelayGet($"api/workflow/definitions/versions/{Uri.EscapeDataString(code)}");

        [HttpGet]
        public Task<IActionResult> NodeTypes() => RelayGet("api/workflow/definitions/node-types");

        [HttpPost]
        [ValidateAntiForgeryToken]
        public Task<IActionResult> Save(Guid id, [FromBody] JsonElement request) => RelayPost($"api/workflow/definitions/{id}/save", request);

        [HttpPost]
        [ValidateAntiForgeryToken]
        public Task<IActionResult> Validate([FromBody] JsonElement request) => RelayPost("api/workflow/definitions/validate", request);

        [HttpPost]
        [ValidateAntiForgeryToken]
        public Task<IActionResult> Publish(Guid id) => RelayPost($"api/workflow/definitions/{id}/publish", new { });

        [HttpPost]
        [ValidateAntiForgeryToken]
        public Task<IActionResult> NewVersion(string code) => RelayPost($"api/workflow/definitions/{Uri.EscapeDataString(code)}/new-version", new { });

        [HttpPost]
        [ValidateAntiForgeryToken]
        public Task<IActionResult> DeleteVersion(Guid id) => RelayPost($"api/workflow/definitions/{id}/delete", new { });

        [HttpPost]
        [ValidateAntiForgeryToken]
        public Task<IActionResult> DeleteWorkflow(string code) => RelayPost($"api/workflow/definitions/{Uri.EscapeDataString(code)}/delete-all", new { });

        // ------------------------------------------------------------------ services

        /// <summary>Programmatic update (e.g. the migration page turning the engine on); the dialog posts SaveService.</summary>
        [HttpPost]
        [ValidateAntiForgeryToken]
        public Task<IActionResult> UpdateService(Guid id, [FromBody] JsonElement request) => RelayPost($"api/workflow/services/{id}/update", request);

        // ------------------------------------------------------------------ designer lookups

        [HttpGet]
        public Task<IActionResult> Roles() => RelayGet("api/workflow/lookups/roles");

        [HttpGet]
        public Task<IActionResult> Permissions() => RelayGet("api/workflow/lookups/permissions");

        [HttpGet]
        public Task<IActionResult> Users(string? term) => RelayGet($"api/workflow/lookups/users?term={Uri.EscapeDataString(term ?? string.Empty)}");

        [HttpGet]
        public Task<IActionResult> Forms() => RelayGet("api/workflow/lookups/forms");

        [HttpGet]
        public Task<IActionResult> StageForms() => RelayGet("api/workflow/lookups/stage-forms");

        /// <summary>The checks with outside systems set up on the site (section ExternalChecks).</summary>
        [HttpGet]
        public Task<IActionResult> ExternalChecks() => RelayGet("api/workflow/lookups/external-checks");

        [HttpGet]
        public Task<IActionResult> ReportFormList() => RelayGet("api/workflow/report-forms");

        [HttpPost]
        [ValidateAntiForgeryToken]
        public Task<IActionResult> SaveReportForm([FromBody] JsonElement request) => RelayPost("api/workflow/report-forms/save", request);

        [HttpGet]
        public Task<IActionResult> StatusOptions() => RelayGet("api/workflow/lookups/statuses");

        [HttpGet]
        public Task<IActionResult> SubjectFields() => RelayGet("api/workflow/lookups/subject-fields");

        [HttpGet]
        public Task<IActionResult> FormFields(string formId) => RelayGet($"api/workflow/lookups/forms/{Uri.EscapeDataString(formId)}/fields");

        [HttpGet]
        public Task<IActionResult> ServicesList() => RelayGet("api/workflow/services/list");

        // ------------------------------------------------------------------ executions (read-only overlay)

        [HttpGet]
        public Task<IActionResult> Instance(string subjectId) => RelayGet($"api/workflow/instances/subject/{Uri.EscapeDataString(subjectId)}");

        [HttpGet]
        public Task<IActionResult> Timeline(string subjectId) => RelayGet($"api/workflow/instances/subject/{Uri.EscapeDataString(subjectId)}/timeline");

        // ------------------------------------------------------------------ migration

        [HttpGet]
        public Task<IActionResult> MigrationOverview(Guid serviceId, string? workflowCode) =>
            RelayGet($"api/workflow/migration/{serviceId}/overview"
                + (string.IsNullOrWhiteSpace(workflowCode) ? string.Empty : "?workflowCode=" + Uri.EscapeDataString(workflowCode)));

        [HttpPost]
        [ValidateAntiForgeryToken]
        public Task<IActionResult> MigrationDryRun([FromBody] JsonElement request) => RelayPost("api/workflow/migration/dry-run", request);

        [HttpPost]
        [ValidateAntiForgeryToken]
        public Task<IActionResult> MigrationExecute([FromBody] JsonElement request) => RelayPost("api/workflow/migration/execute", request);

        [HttpGet]
        public Task<IActionResult> UpgradeOverview(string code) => RelayGet($"api/workflow/migration/upgrade/{Uri.EscapeDataString(code)}/overview");

        [HttpPost]
        [ValidateAntiForgeryToken]
        public Task<IActionResult> UpgradeExecute([FromBody] JsonElement request) => RelayPost("api/workflow/migration/upgrade/execute", request);

        // ------------------------------------------------------------------ statuses

        [HttpGet]
        public Task<IActionResult> StatusList(Guid? serviceId) =>
            RelayGet("api/workflow/statuses/list" + (serviceId == null ? string.Empty : $"?serviceId={serviceId}"));

        [HttpPost]
        [ValidateAntiForgeryToken]
        public Task<IActionResult> DeleteStatus(int id) => RelayPost($"api/workflow/statuses/{id}/delete", new { });

        // ------------------------------------------------------------------ users and roles

        [HttpGet]
        public Task<IActionResult> DirectoryInfo() => RelayGet("api/workflow/directory/info");

        [HttpGet]
        public Task<IActionResult> DirectoryUsers(string? search, string? role, bool includeInactive, int pageNumber = 1, int pageSize = 20) =>
            RelayGet("api/workflow/directory/users" + QueryString.Create(new Dictionary<string, string?>
            {
                ["search"] = search,
                ["role"] = role,
                ["includeInactive"] = includeInactive ? "true" : "false",
                ["pageNumber"] = pageNumber.ToString(),
                ["pageSize"] = pageSize.ToString()
            }));

        [HttpGet]
        public Task<IActionResult> DirectoryUser(string userId) => RelayGet($"api/workflow/directory/users/{Uri.EscapeDataString(userId)}");

        [HttpPost]
        [ValidateAntiForgeryToken]
        public Task<IActionResult> SetUserRoles(string userId, [FromBody] JsonElement request) =>
            RelayPost($"api/workflow/directory/users/{Uri.EscapeDataString(userId)}/roles", request);

        [HttpGet]
        public Task<IActionResult> DirectoryRoles() => RelayGet("api/workflow/directory/roles");

        [HttpPost]
        [ValidateAntiForgeryToken]
        public Task<IActionResult> DeleteDirectoryRole(int id) => RelayPost($"api/workflow/directory/roles/{id}/delete", new { });

        [HttpPost]
        [ValidateAntiForgeryToken]
        public Task<IActionResult> DirectorySync() => RelayPost("api/workflow/directory/sync", new { });

        // ------------------------------------------------------------------ organisation

        [HttpGet]
        public Task<IActionResult> OrgUnits(bool includeInactive = true) =>
            RelayGet($"api/workflow/organisation/units?includeInactive={(includeInactive ? "true" : "false")}");

        [HttpGet]
        public Task<IActionResult> Designations(bool includeInactive = true) =>
            RelayGet($"api/workflow/organisation/designations?includeInactive={(includeInactive ? "true" : "false")}");

        [HttpPost]
        [ValidateAntiForgeryToken]
        public Task<IActionResult> SyncOrganisation() => RelayPost("api/workflow/organisation/sync", new { });

        [HttpGet]
        public Task<IActionResult> OrgUsers(string? search, int? orgUnitId, int? designationId, bool unmapped, int pageNumber = 1, int pageSize = 25) =>
            RelayGet("api/workflow/organisation/users" + QueryString.Create(new Dictionary<string, string?>
            {
                ["search"] = search,
                ["orgUnitId"] = orgUnitId?.ToString(),
                ["designationId"] = designationId?.ToString(),
                ["unmapped"] = unmapped ? "true" : "false",
                ["pageNumber"] = pageNumber.ToString(),
                ["pageSize"] = pageSize.ToString()
            }));

        [HttpPost]
        [ValidateAntiForgeryToken]
        public Task<IActionResult> SetPrimaryPostings([FromBody] JsonElement request) =>
            RelayPost("api/workflow/organisation/users/primary-posting", request);

        [HttpGet]
        public Task<IActionResult> UserPostings(string userId) => RelayGet($"api/workflow/organisation/postings/{Uri.EscapeDataString(userId)}");

        [HttpPost]
        [ValidateAntiForgeryToken]
        public Task<IActionResult> SaveUserPostings(string userId, [FromBody] JsonElement request) =>
            RelayPost($"api/workflow/organisation/postings/{Uri.EscapeDataString(userId)}/save", request);

        // ------------------------------------------------------------------ relay helpers

        private async Task<IActionResult> RelayGet(string url) =>
            Relay(await _httpService.GetAsync<JsonElement>(url));

        /// <summary>Every POST relay checks ModelState (binding of the body and route values) before calling the API.</summary>
        private async Task<IActionResult> RelayPost(string url, object payload)
        {
            if (!ModelState.IsValid)
                return Json(new { success = false, message = FirstModelError() });
            return Relay(await _httpService.PostAsync<JsonElement>(url, payload));
        }

        private string FirstModelError() =>
            ModelState.Values.SelectMany(v => v.Errors).Select(e => e.ErrorMessage).FirstOrDefault(m => !string.IsNullOrWhiteSpace(m))
            ?? "The request is not valid.";

        /// <summary>The API always answers with { success, message, data }; an empty body becomes a generic error.</summary>
        private IActionResult Relay(JsonElement response) =>
            response.ValueKind == JsonValueKind.Object
                ? Json(response)
                : Json(new { success = false, message = "No response from the server." });
    }
}
