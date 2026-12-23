using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Caching.Memory;
using ATOGRegistration.Application.DTOs;
using ATOGRegistration.Http.Abstractions;
using ATOGRegistration.Shared.Models;
using ATOGRegistration.Web.Middleware;

namespace ATOGRegistration.Web.Controllers
{
    [Authorize]
    public class FormsController : Controller
    {
        private readonly IHttpService _httpService;
        private readonly ILogger<FormsController> _logger;
        private readonly IMemoryCache _memoryCache;
        private readonly IConfiguration _configuration;
        private const string DashboardCacheVersionKey = "Dashboard:CacheVersion";

        public FormsController(IHttpService httpService, ILogger<FormsController> logger, IMemoryCache memoryCache, IConfiguration configuration)
        {
            _configuration = configuration;
            _httpService = httpService;
            _logger = logger;
            _memoryCache = memoryCache;
        }

        // List available forms for submission
        public async Task<IActionResult> Index()
        {
            try
            {
                // The published forms applicants fill in (not the officers' stage forms)
                var response = await _httpService.GetAsync<ApiResponseDto<List<FormListItem>>>("api/formbuilder/active");
                var forms = (response?.Data ?? new List<FormListItem>())
                    .Select(f => new FormDefinitionDto { Id = f.Id, Name = f.Name, Description = f.Description, Version = f.Version, Status = "Published" })
                    .ToList();
                ViewBag.Instructions = forms.Where(f => !string.IsNullOrEmpty(f.Id)).DistinctBy(f => f.Id)
                    .ToDictionary(f => f.Id!, f => InstructionsController.ViewNameFor(_configuration, f.Id));
                return View(forms);
            }
            catch (Exception ex) when (ex is not UnauthorizedApiException)
            {
                _logger.LogError(ex, "Error loading forms");
                // Shown on this page (TempData would wait for the next page, e.g. the login page after sign-out)
                ViewData["Error"] = "Error loading forms";
                return View(new List<FormDefinitionDto>());
            }
        }

        // Display form for submission
        [HttpGet]
        public async Task<IActionResult> Submit(string id, string? applicationId, int? ack)
        {
            // A new application of a form with instructions ("Instructions:Forms") opens them first
            var instructions = InstructionsController.ViewNameFor(_configuration, id);
            if (instructions != null && string.IsNullOrEmpty(applicationId) && ack != 1)
                return RedirectToAction("Index", "Instructions", new { name = instructions, formId = id });

            try
            {
                TempData["ReturnTo"] = Request.Headers.Referer.ToString() ?? "/";
                // Load the published version of the form for filling
                var response = await _httpService.GetAsync<ApiResponseDto<FormDefinitionDto>>($"api/formbuilder/getpublishedform/{id}");

                if (response?.Success == true && response.Data != null)
                {
                    ViewBag.ApplicationId = applicationId;
                    return View(response.Data);
                }

                TempData["Error"] = response?.Message ?? "Form not found or not published";
                return RedirectToLocal();
            }
            catch (Exception ex) when (ex is not UnauthorizedApiException)
            {
                _logger.LogError(ex, "Error loading form {FormId}", id);
                TempData["Error"] = "Error loading form";
                return RedirectToLocal();
            }
        }

        // Submit form data
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> SubmitForm([FromBody] SubmitFormDto request)
        {
            if (!ModelState.IsValid)
                return Json(new { success = false, message = ModelState.Values.SelectMany(v => v.Errors).Select(e => e.ErrorMessage).FirstOrDefault(m => !string.IsNullOrWhiteSpace(m)) ?? "The form could not be read. Refresh the page and try again." });

            try
            {
                var response = await _httpService.PostAsync<ApiResponseDto<FormSubmissionDto>>("api/formsubmissions/submit", request);

                // Invalidate dashboard caches when form is submitted successfully
                if (response?.Success == true)
                {
                    _logger.LogInformation("Dashboard caches invalidated after form submission");
                }

                return Json(response);
            }
            catch (Exception ex) when (ex is not UnauthorizedApiException)
            {
                _logger.LogError(ex, "Error submitting form {FormId}", request.FormDefinitionId);
                return Json(new { success = false, message = "Error submitting form" });
            }
        }

        [HttpGet]
        public async Task<IActionResult> Edit(string id, string applicationId, string? wfAction)
        {
            try
            {
                TempData["ReturnTo"] = Request.Headers.Referer.ToString() ?? "/";
                if (string.IsNullOrWhiteSpace(id))
                {
                    TempData["Error"] = "Form ID is required";
                    return RedirectToLocal();
                }
                if (string.IsNullOrWhiteSpace(applicationId))
                {
                    TempData["Error"] = "Application ID is required";
                    return RedirectToLocal();
                }
                // Get form definition + previously submitted data
                var response = await _httpService.GetAsync<ApiResponseDto<FormEditDto>>($"api/formsubmissions/getformforedit/{id}/{applicationId}");
                if (response?.Success == true && response.Data != null)
                {
                    ViewData["WorkflowEditableFields"] = await EditActionFieldsAsync(applicationId, wfAction)
                        ?? await GetWorkflowEditableFieldsAsync(applicationId);
                    return View(response.Data);
                }
                TempData["Error"] = response?.Message ?? "Submitted form not found";
                return RedirectToLocal();
            }
            catch (Exception ex) when (ex is not UnauthorizedApiException)
            {
                _logger.LogError(ex, "Error loading form for editing. FormId: {FormId}, ApplicationId: {ApplicationId}", id, applicationId);
                TempData["Error"] = "Error loading submitted form";
                return RedirectToLocal();
            }
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> UpdateForm([FromBody] UpdateFormDto request)
        {
            if (!ModelState.IsValid)
                return Json(new { success = false, message = ModelState.Values.SelectMany(v => v.Errors).Select(e => e.ErrorMessage).FirstOrDefault(m => !string.IsNullOrWhiteSpace(m)) ?? "The form could not be read. Refresh the page and try again." });

            try
            {
                var response = await _httpService.PutAsync<ApiResponseDto<FormSubmissionDto>>("api/formsubmissions/update", request);

                // Invalidate dashboard caches when form is updated successfully
                if (response?.Success == true)
                {
                    _logger.LogInformation("Dashboard caches invalidated after form update");
                }

                if (response != null && response.Success)
                {
                    return Json(new
                    {
                        success = true,
                        message = response.Message ?? "Form updated successfully"
                    });
                }
                return Json(new
                {
                    success = false,
                    message = response?.Message ?? "Unable to update the form."
                });
            }
            catch (Exception ex) when (ex is not UnauthorizedApiException)
            {
                _logger.LogError(ex, "Error updating form {FormId}", request.FormDefinitionId);
                return Json(new
                {
                    success = false,
                    message = "Error updating form"
                });
            }
        }

        [HttpGet]
        public async Task<IActionResult> ConvertFormBToA(string applicationId, string formid)
        {
            try
            {
                TempData["ReturnTo"] = Request.Headers.Referer.ToString() ?? "/";
                if (string.IsNullOrWhiteSpace(formid))
                {
                    TempData["Error"] = "Form ID is required";
                    return RedirectToLocal();
                }
                if (string.IsNullOrWhiteSpace(applicationId))
                {
                    TempData["Error"] = "Application ID is required";
                    return RedirectToLocal();
                }

                //Get active forms
                var formResponse = await _httpService.GetAsync<ApiResponseDto<List<FormListItem>>>("api/formbuilder/active");
                if (formResponse?.Success != true || formResponse.Data == null)
                {
                    TempData["Error"] = "Unable to load active forms.";
                    return RedirectToLocal();
                }

                var activeForms = formResponse.Data;
                var formA = activeForms.FirstOrDefault(x => !string.IsNullOrWhiteSpace(x.Name) && x.Name.Contains("Form A", StringComparison.OrdinalIgnoreCase));
                if (formA == null || string.IsNullOrWhiteSpace(formA.Id))
                {
                    TempData["Error"] = "Form A has not been created.";
                    return RedirectToLocal();
                }
                if (string.Equals(formid, formA.Id, StringComparison.OrdinalIgnoreCase))
                {
                    TempData["Error"] = "Operation failed. You are trying to convert Form A to Form A.";
                    return RedirectToLocal();
                }

                // Get form definition + previously submitted data
                var response = await _httpService.GetAsync<ApiResponseDto<FormEditDto>>($"api/formsubmissions/getformforconvert/{formid}/{applicationId}");

                if (response?.Success != true || response.Data == null)
                {
                    TempData["Error"] = response?.Message ?? "Submitted form not found";
                    return RedirectToLocal();
                }

                var formADetails = await _httpService.GetAsync<ApiResponseDto<FormDefinitionDto>>($"api/formbuilder/getbyid/{formA.Id}");
                if (formADetails?.Success != true || formADetails.Data == null)
                {
                    TempData["Error"] = formADetails?.Message ?? "Unable to load Form A definition.";
                    return RedirectToLocal();
                }

                var formEdit = response.Data;
                // Replace form definition information with Form A
                var formADefinition = formADetails.Data;
                formEdit.FormDefinitionId = formADefinition.Id;
                formEdit.Name = formADefinition.Name;
                formEdit.Description = formADefinition.Description;
                formEdit.SchemaJson = formADefinition.SchemaJson;
                return View(formEdit);
            }
            catch (Exception ex) when (ex is not UnauthorizedApiException)
            {
                _logger.LogError(ex, "Error converting Form B to Form A. FormId: {FormId}, ApplicationId: {ApplicationId}", formid, applicationId);
                TempData["Error"] = "Error loading submitted form";
                return RedirectToLocal();
            }
        }

        // Get submission details
        [HttpGet]
        public async Task<IActionResult> ViewSubmission(string id, string applicationId)
        {
            try
            {
                TempData["ReturnTo"] = Request.Headers.Referer.ToString() ?? "/";
                if (string.IsNullOrWhiteSpace(id))
                {
                    TempData["Error"] = "Form ID is required";
                    return RedirectToLocal();
                }
                if (string.IsNullOrWhiteSpace(applicationId))
                {
                    TempData["Error"] = "Application ID is required";
                    return RedirectToLocal();
                }

                var formResponse = await _httpService.GetAsync<ApiResponseDto<FormEditDto>>($"api/formsubmissions/getformforedit/{id}/{applicationId}");

                if (formResponse?.Success == true && formResponse.Data != null)
                {
                    ViewBag.FormSchema = formResponse.Data.SchemaJson;
                    return View(formResponse.Data);
                }

                TempData["Error"] = formResponse?.Message ?? "Submission not found";
                return RedirectToLocal();
            }
            catch (Exception ex) when (ex is not UnauthorizedApiException)
            {
                _logger.LogError(ex, "Error loading submission {Id}", id);
                TempData["Error"] = "Error loading submission";
                return RedirectToLocal();
            }
        }

        /// <summary>
        /// The application's form printed (Views/Shared/PrintedForm; settings and layout per form, and for officers apart,
        /// in Admin ? Workflows ? Report forms ? Print): the printable page, or with pdf=true its PDF. Read like ViewSubmission, so the same users may.
        /// </summary>
        [HttpGet]
        public async Task<IActionResult> PrintSubmission(string id, string applicationId, bool pdf,
            [FromServices] ATOGRegistration.Web.Services.PrintedForms.IPrintedFormBuilder builder, [FromServices] IWebHostEnvironment environment)
        {
            if (string.IsNullOrWhiteSpace(id) || string.IsNullOrWhiteSpace(applicationId))
                return NotFound();

            var response = await _httpService.GetAsync<ApiResponseDto<FormEditDto>>($"api/formsubmissions/getformforedit/{Uri.EscapeDataString(id)}/{Uri.EscapeDataString(applicationId)}");
            var form = response is { Success: true } ? response.Data : null;
            if (form == null || !form.Print.Enabled)
                return NotFound();

            var model = await builder.BuildAsync(form.Name, form.SchemaJson, form.DataJson, form.Print);
            model.FormId = form.FormDefinitionId;
            model.SubjectId = applicationId;
            model.PdfUrl = Url.Action(nameof(PrintSubmission), new { id, applicationId, pdf = true });
            // Always known to a template (application.number…); the standard layout shows them when set to
            var details = new List<(string Label, string? Value, string Key)>
            {
                ("Application no.", form.ApplicationNumber, "number"), ("Applicant", form.Beneficiary, "applicant"), ("Status", form.StatusDisplayName, "status"),
                ("District", form.DistrictName, "district"), ("Block", form.BlockName, "block"), ("GPU", form.GPUName, "gpu")
            };
            model.Details = details.Where(d => !string.IsNullOrWhiteSpace(d.Value))
                .Select(d => new ATOGRegistration.Web.Models.PrintedForms.PrintedDetail(d.Label, d.Value!, d.Key)).ToList();
            await builder.ApplyLayoutAsync(model);

            return pdf
                ? await ATOGRegistration.Web.Services.PrintedForms.PrintedFormResults.PdfAsync(this, environment, _logger, model,
                    form.Name + (string.IsNullOrEmpty(form.ApplicationNumber) ? string.Empty : "-" + form.ApplicationNumber))
                : ATOGRegistration.Web.Services.PrintedForms.PrintedFormResults.PageOf(this, model);
        }

        // View submission history
        public IActionResult MySubmissions()
        {
            return View();
        }

        // Load submissions via AJAX
        [HttpPost]
        public async Task<IActionResult> ListSubmissions([FromBody] PagedRequest request)
        {
            try
            {
                var response = await _httpService.PostAsync<ApiResponseDto<PaginatedResult<FormSubmissionDto>>>("api/formsubmissions/list", request);

                if (response?.Success == true)
                    return Json(response.Data);

                return Json(new { success = false, message = response?.Message ?? "Error loading submissions" });
            }
            catch (Exception ex) when (ex is not UnauthorizedApiException)
            {
                _logger.LogError(ex, "Error loading submissions");
                return Json(new { success = false, message = "Error loading submissions" });
            }
        }

        /// <summary>
        /// Opened by an after-end "edit" action (?wfAction=key) the user may take: its questions as a JSON array (every
        /// other question is read-only; the API keeps their answers too). Null when it is not such an action.
        /// </summary>
        private async Task<string?> EditActionFieldsAsync(string applicationId, string? actionKey)
        {
            if (string.IsNullOrWhiteSpace(actionKey))
                return null;
            try
            {
                var actions = await _httpService.GetAsync<ApiResponseDto<List<ApplicationWorkflowActionDto>>>(
                    $"api/workflow/tasks/subject/{Uri.EscapeDataString(applicationId)}/end-actions");
                var fields = actions?.Data?.FirstOrDefault(a => a.Key == actionKey)?.EditableFields;
                return fields is { Count: > 0 } ? System.Text.Json.JsonSerializer.Serialize(fields) : null;
            }
            catch (Exception ex) when (ex is not UnauthorizedApiException)
            {
                _logger.LogDebug(ex, "No edit action {Action} for application {ApplicationId}", actionKey, applicationId);
                return null;
            }
        }

        /// <summary>
        /// When a workflow returned this application to the current user with specific fields (or an officer step lets the
        /// officer edit only some fields), returns those field names
        /// as a JSON array (the edit screen makes every other question read-only). "[]" means no restriction.
        /// </summary>
        private async Task<string> GetWorkflowEditableFieldsAsync(string applicationId)
        {
            try
            {
                var task = await _httpService.GetAsync<System.Text.Json.JsonElement>($"api/workflow/tasks/subject/{Uri.EscapeDataString(applicationId)}");
                if (task.ValueKind == System.Text.Json.JsonValueKind.Object
                    && task.TryGetProperty("data", out var data) && data.ValueKind == System.Text.Json.JsonValueKind.Object
                    && data.TryGetProperty("task", out var info) && info.TryGetProperty("taskType", out var type)
                    // The applicant's correction (2), or an officer step that lets the officer edit some fields (1)
                    && (type.ToString() == "2" || (type.ToString() == "1" && data.TryGetProperty("formAccess", out var access) && access.GetString() == "editable"))
                    && data.TryGetProperty("editableFields", out var fields) && fields.ValueKind == System.Text.Json.JsonValueKind.Array)
                {
                    // Returned for the payment only: every question is read-only, the fee box stays
                    if (type.ToString() == "2" && data.TryGetProperty("paymentOnly", out var paymentOnly) && paymentOnly.ValueKind == System.Text.Json.JsonValueKind.True)
                        ViewData["WorkflowPaymentOnly"] = true;
                    var names = fields.EnumerateArray().Select(f => f.GetString()).Where(f => !string.IsNullOrEmpty(f)).ToList();
                    return System.Text.Json.JsonSerializer.Serialize(names); // default encoder escapes <, > and & for script embedding
                }
            }
            catch (Exception ex) when (ex is not UnauthorizedApiException)
            {
                // Workflow data is optional on this screen (legacy applications, or no workflow permissions)
                _logger.LogDebug(ex, "No workflow field restrictions for application {ApplicationId}", applicationId);
            }
            return "[]";
        }

        public IActionResult RedirectToLocal()
        {
            var returnUrl = TempData["ReturnTo"]?.ToString();

            // The Referer is absolute: keep its path when it is this site, else the user lands on the dashboard
            if (Uri.TryCreate(returnUrl, UriKind.Absolute, out var referer)
                && string.Equals(referer.Authority, Request.Host.Value, StringComparison.OrdinalIgnoreCase))
                returnUrl = referer.PathAndQuery;

            if (!string.IsNullOrWhiteSpace(returnUrl) && Url.IsLocalUrl(returnUrl))
            {
                return LocalRedirect(returnUrl);
            }

            return LocalRedirect("/");
        }
    }
}
