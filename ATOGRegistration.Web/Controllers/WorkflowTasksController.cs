using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using ATOGRegistration.Application.DTOs;
using ATOGRegistration.Http.Abstractions;
using ATOGRegistration.Shared.Models;
using ATOGRegistration.Web.Services;
using System.Text.Json;

namespace ATOGRegistration.Web.Controllers
{
    /// <summary>
    /// AJAX relays for work on workflow-managed applications, used by the workflow panel on review pages and the
    /// action buttons of the applications list. JSON from /api/workflow/* is passed through as-is.
    /// </summary>
    [Authorize]
    public partial class WorkflowTasksController : Controller
    {
        private readonly IHttpService _httpService;
        private readonly IWorkflowActionDialog _actionDialog;

        public WorkflowTasksController(IHttpService httpService, IWorkflowActionDialog actionDialog)
        {
            _httpService = httpService;
            _actionDialog = actionDialog;
        }

        /// <summary>Opens the review page of a workflow subject (SDMIS: the latest form submission of the application). Used by notification links.</summary>
        public async Task<IActionResult> Open(string subjectId)
        {
            var response = await _httpService.GetAsync<ApiResponseDto<ApplicationDto>>($"api/applications/getapplicationById/{Uri.EscapeDataString(subjectId)}");
            var form = response?.Data?.Forms.OrderByDescending(f => f.SubmittedOn).FirstOrDefault();
            if (form == null)
            {
                TempData["Error"] = response?.Message ?? "Application not found.";
                return Redirect("/Applications/Index");
            }

            return Redirect($"/Forms/ViewSubmission?id={Uri.EscapeDataString(form.FormDefinitionId)}&applicationId={Uri.EscapeDataString(subjectId)}");
        }

        // ------------------------------------------------------------------ panel / list relays

        /// <summary>
        /// Workflow panel body for a review page (partial). Empty when the record is not workflow-managed, or the
        /// workflow cannot be read for this user, so the page keeps its legacy buttons.
        /// </summary>
        [HttpGet]
        public async Task<IActionResult> Panel(string subjectId, string? formId, string? editUrl, string? paymentUrl, string? generateUrl)
        {
            var query = string.IsNullOrEmpty(formId) ? string.Empty : $"?formId={Uri.EscapeDataString(formId)}";
            var response = await _httpService.GetAsync<ApiResponseDto<WorkflowPanelDto?>>($"api/workflow/tasks/subject/{Uri.EscapeDataString(subjectId)}/panel{query}");
            if (response is not { Success: true } || response.Data == null)
                return Content(string.Empty);

            // Only local links are rendered from the query string
            ViewData["EditUrl"] = LocalUrl(editUrl);
            ViewData["PaymentUrl"] = LocalUrl(paymentUrl);
            ViewData["GenerateUrl"] = LocalUrl(generateUrl);
            return PartialView("_pvWorkflowPanel", response.Data);
        }

        private string? LocalUrl(string? url) => !string.IsNullOrEmpty(url) && Url.IsLocalUrl(url) ? url : null;

        /// <summary>
        /// Workflow figures for dashboard widgets (data provider source "/WorkflowTasks/Kpis").
        /// Query string is passed through: Service, District, Block, From, To.
        /// </summary>
        [HttpGet]
        public Task<IActionResult> Kpis() => RelayGet("api/workflow/reports/kpis" + Request.QueryString);

        [HttpGet]
        public Task<IActionResult> Candidates(Guid taskId, string actionKey) =>
            RelayGet($"api/workflow/tasks/{taskId}/candidates/{Uri.EscapeDataString(actionKey)}");



        /// <summary>
        /// The transfer dialog's choices of a jurisdiction level under the chosen value of a level above it (parentLevel;
        /// none: the one right above), limited to what the application's form can hold (formId).
        /// </summary>
        [HttpGet]
        public async Task<IActionResult> JurisdictionChoices(string level, string? parent, string? parentLevel, string? formId)
        {
            var query = new List<string>();
            if (!string.IsNullOrWhiteSpace(parent))
                query.Add("parent=" + Uri.EscapeDataString(parent));
            if (!string.IsNullOrWhiteSpace(parentLevel))
                query.Add("parentLevel=" + Uri.EscapeDataString(parentLevel));
            if (!string.IsNullOrWhiteSpace(formId))
                query.Add("formId=" + Uri.EscapeDataString(formId));
            var url = $"api/workflow/tasks/jurisdiction-choices/{Uri.EscapeDataString(level ?? string.Empty)}"
                + (query.Count == 0 ? string.Empty : "?" + string.Join("&", query));
            var response = await _httpService.GetAsync<ApiResponseDto<List<WorkflowOptionDto>>>(url);
            return Json(response?.Data ?? new List<WorkflowOptionDto>());
        }

        /// <summary>
        /// The dialog's officers for the next step of a button that lets the officer pick them, once a step is chosen
        /// (send to step): the user's own task on the application, looked up again from the panel.
        /// </summary>
        [HttpGet]
        public async Task<IActionResult> NextOfficers(string subjectId, string actionKey, string? formId, string? targetNodeId)
        {
            var model = new WorkflowActionFormDto { Mode = WorkflowActionDialog.ActionMode, SubjectId = subjectId ?? string.Empty, ActionKey = actionKey ?? string.Empty, FormId = formId };
            if (await _actionDialog.DescribeAsync(model) is { } problem || model.TaskId == null)
                return Json(new List<WorkflowOptionDto>());
            return Json(await _actionDialog.NextOfficersAsync(model.TaskId.Value, model.ActionKey, targetNodeId));
        }

        /// <summary>
        /// Sends the user the one-time code of a button that asks for one: the user's own task on the application, looked
        /// up again from the panel. Answers where it went and when another can be asked for.
        /// </summary>
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> SendOtp([FromBody] WorkflowSendOtpDto request)
        {
            if (!ModelState.IsValid)
                return Json(ApiResponseDto<string>.Error("Choose the action first."));
            var model = new WorkflowActionFormDto { Mode = WorkflowActionDialog.ActionMode, SubjectId = request.SubjectId, ActionKey = request.ActionKey, FormId = request.FormId };
            var problem = await _actionDialog.DescribeAsync(model);
            if (problem != null || model.TaskId == null)
                return Json(ApiResponseDto<string>.Error(problem ?? "This action is no longer available. Refresh the page."));
            return await RelayPost("api/workflow/tasks/otp", new { taskId = model.TaskId, actionKey = model.ActionKey });
        }

        /// <summary>The panel's document checklist: one document's status and remarks, on the user's own task.</summary>
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> CheckDocument([FromBody] WorkflowDocumentCheckRequestDto request)
        {
            if (!ModelState.IsValid)
                return Json(ApiResponseDto<string>.Error("Choose the document and its status."));
            var panel = await _httpService.GetAsync<ApiResponseDto<WorkflowPanelDto?>>($"api/workflow/tasks/subject/{Uri.EscapeDataString(request.SubjectId)}/panel");
            if (panel?.Data is not { TaskId: { } taskId, DocumentChecks.CanCheck: true })
                return Json(ApiResponseDto<string>.Error(panel?.Message ?? "You cannot check documents on this application now."));
            return await RelayPost("api/workflow/tasks/document-check", new { taskId, field = request.Field, status = request.Status, remarks = request.Remarks });
        }

        /// <summary>Approves or rejects a transfer waiting for approval: { requestId, approve, remarks }.</summary>
        [HttpPost]
        [ValidateAntiForgeryToken]
        public Task<IActionResult> DecideTransfer([FromBody] WorkflowDecideTransferDto request) => RelayPost("api/workflow/tasks/transfers/decide", request);

        /// <summary>One-click actions without a dialog (pulling an application). Dialog actions post SubmitAction.</summary>
        [HttpPost]
        [ValidateAntiForgeryToken]
        public Task<IActionResult> Execute([FromBody] WorkflowPullRequestDto request) => RelayPost("api/workflow/tasks/action", request);

        /// <summary>Reports an event (payment received, report uploaded…) for a Wait for Event step.</summary>
        [HttpPost]
        [ValidateAntiForgeryToken]
        public Task<IActionResult> SignalEvent([FromBody] WorkflowEventSignalDto request) => RelayPost("api/workflow/instances/event", request);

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

        private IActionResult Relay(JsonElement response) =>
            response.ValueKind == JsonValueKind.Object
                ? Json(response)
                : Json(new { success = false, message = "No response from the server." });
    }
}
