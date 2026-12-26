using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Caching.Memory;
using Platform.Application.DTOs;
using Platform.Application.Helpers;
using Platform.Http.Abstractions;
using Platform.Shared.Models;
using Platform.Web.Models.Instructions;

namespace Platform.Web.Controllers
{
    [Authorize]
    public class ApplicationsController : Controller
    {
        private readonly IHttpService _httpService;
        private readonly ILogger<ApplicationsController> _logger;
        private readonly IMemoryCache _memoryCache;
        private readonly IConfiguration _configuration;

        private const string DashboardCacheVersionKey = "Dashboard:CacheVersion";

        public ApplicationsController(IHttpService httpService, ILogger<ApplicationsController> logger, IMemoryCache memoryCache,
            IConfiguration configuration)
        {
            _configuration = configuration;
            _httpService = httpService;
            _logger = logger;
            _memoryCache = memoryCache;
        }
        [ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
        public IActionResult Index([FromQuery] ApplicationListQuery query)
        {
            if (!ModelState.IsValid ||
                (Request.Query.ContainsKey(nameof(ApplicationListQuery.DashboardCategory)) &&
                 (query.DashboardCategory == null || OfficerDashboardCategory.Resolve(query.DashboardCategory) == null)))
                return BadRequest("Invalid application filters.");
            return View(query);
        }

        /// <summary>Applications table and pager (partial), loaded into Index and paged by the shared grid pager.</summary>
        [HttpGet]
        [ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
        public async Task<IActionResult> List([FromQuery] ApplicationListQuery query)
        {
            try
            {
                if (!ModelState.IsValid ||
                    (Request.Query.ContainsKey(nameof(ApplicationListQuery.DashboardCategory)) &&
                     (query.DashboardCategory == null || OfficerDashboardCategory.Resolve(query.DashboardCategory) == null)))
                    return BadRequest("Invalid application filters.");
                var userId = SsoClaims.UserId(User);
                if (string.IsNullOrWhiteSpace(userId))
                    return Unauthorized();

                // Page drill-down parameters arrive as a scalar comma-separated list.
                // A present but empty parameter must not silently revert to the full application list.
                var hasIds = Request.Query.ContainsKey(nameof(ApplicationListQuery.ApplicationIds));
                var request = new ApplicationListRequest
                {
                    PageNumber = Math.Max(query.PageNo, 1),
                    PageSize = query.PageSize is > 0 and <= 100 ? query.PageSize : 10,
                    SearchTerm = query.SearchTerm ?? string.Empty,
                    ApplicationNumber = query.ApplicationNumber,
                    FormDefinitionId = query.FormDefinitionId,
                    FormName = query.FormName,
                    ApplicantName = query.ApplicantName,
                    Gender = query.Gender,
                    DistrictID = query.DistrictID,
                    DistrictName = query.DistrictName,
                    DateOfBirthFrom = query.DateOfBirthFrom,
                    DateOfBirthTo = query.DateOfBirthTo,
                    ContactNumber = query.ContactNumber,
                    Status = query.Status,
                    StatusDetailID = query.StatusDetailID,
                    SortBy = query.SortBy ?? string.Empty,
                    SortDescending = query.SortDescending,
                    DashboardCategory = query.DashboardCategory,
                    ApplicationIds = hasIds
                        ? (query.ApplicationIds ?? string.Empty).Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries).ToList()
                        : null
                };
                var result = await _httpService.PostAsync<ApiResponseDto<PaginatedResult<ApplicationListItemDto>>>($"/api/applications/getapplicationlistbyuser/{userId}", request);
                if (result is not { Success: true } || result.Data == null)
                {
                    ViewData["Error"] = result?.Message ?? "Failed to load applications";
                    return PartialView("_pvApplicationList", PaginatedResult<ApplicationListItemDto>.Create(Array.Empty<ApplicationListItemDto>(), 0, request.PageNumber, request.PageSize));
                }
                return PartialView("_pvApplicationList", result.Data);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error loading applications");
                ViewData["Error"] = "Error loading applications";
                return PartialView("_pvApplicationList", PaginatedResult<ApplicationListItemDto>.Create(Array.Empty<ApplicationListItemDto>(), 0, query.PageNo, query.PageSize));
            }
        }

        public async Task<IActionResult> Create(Guid formId, Guid? applicationId)
        {
            try
            {
                var form = await _httpService.GetAsync<ApiResponseDto<FormDefinitionDto>>($"/api/formbuilder/getbyid/{formId}");
                if (form?.Success == true && form.Data != null)
                {
                    ViewBag.ApplicationId = applicationId?.ToString();
                    return View(form.Data);
                }

                TempData["Error"] = "Form not found";
                return RedirectToAction("Index");
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error loading form {FormId}", formId);
                TempData["Error"] = "Error loading form";
                return RedirectToAction("Index");
            }
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Submit([FromBody] SubmitFormDto request)
        {
            if (!ModelState.IsValid)
                return Json(new { success = false, message = ModelState.Values.SelectMany(v => v.Errors).Select(e => e.ErrorMessage).FirstOrDefault(m => !string.IsNullOrWhiteSpace(m)) ?? "The form could not be read. Refresh the page and try again." });

            try
            {
                var result = await _httpService.PostAsync<ApiResponseDto<FormSubmissionDto>>("/api/formsubmissions/submit", request);
                return Json(result);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error submitting application");
                return Json(new { success = false, message = "Error submitting application" });
            }
        }

        /// <summary>
        /// Renew button of a licence: creates (or reopens) the renewal application, prefilled from the licence's last
        /// application, and returns the page to continue it on.
        /// </summary>
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Renew(Guid licenceId)
        {
            if (!ModelState.IsValid || licenceId == Guid.Empty)
                return Json(new { success = false, message = "Say which licence to renew." });

            try
            {
                var response = await _httpService.PostAsync<ApiResponseDto<RenewalApplicationDto>>($"/api/licences/{licenceId}/renew", null!);
                if (response is not { Success: true } || response.Data == null)
                    return Json(new { success = false, message = response?.Message ?? "The renewal could not be started." });

                var data = response.Data;
                // Renewing by paying the fee only, or the renewal application's form
                var url = data.PaymentPurpose != null
                    ? $"/Payments/Pay?applicationId={Uri.EscapeDataString(data.ApplicationId)}&purpose={Uri.EscapeDataString(data.PaymentPurpose)}"
                    : InstructionsController.Before(_configuration, Url, data.FormDefinitionId, InstructionKinds.Renewal,
                        $"/Forms/Edit?id={Uri.EscapeDataString(data.FormDefinitionId)}&applicationId={Uri.EscapeDataString(data.ApplicationId)}");
                return Json(new { success = true, message = response.Message, url });
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error starting the renewal of licence {LicenceId}", licenceId);
                return Json(new { success = false, message = "Error starting the renewal" });
            }
        }

        /// <summary>Request change of a licence: creates (or reopens) the change request, prefilled, and returns its form page.</summary>
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Amend(Guid licenceId)
        {
            if (!ModelState.IsValid || licenceId == Guid.Empty)
                return Json(new { success = false, message = "Say which licence to change." });

            try
            {
                var response = await _httpService.PostAsync<ApiResponseDto<RenewalApplicationDto>>($"/api/licences/{licenceId}/amend", null!);
                if (response is not { Success: true } || response.Data == null)
                    return Json(new { success = false, message = response?.Message ?? "The change could not be started." });
                var data = response.Data;
                return Json(new
                {
                    success = true,
                    message = response.Message,
                    url = InstructionsController.Before(_configuration, Url, data.FormDefinitionId, InstructionKinds.Change,
                        $"/Forms/Edit?id={Uri.EscapeDataString(data.FormDefinitionId)}&applicationId={Uri.EscapeDataString(data.ApplicationId)}")
                });
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error starting the change of licence {LicenceId}", licenceId);
                return Json(new { success = false, message = "Error starting the change" });
            }
        }

        /// <summary>Request extension of a licence: creates (or reopens) the extension request, prefilled, and returns its form page.</summary>
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Extend(Guid licenceId)
        {
            if (!ModelState.IsValid || licenceId == Guid.Empty)
                return Json(new { success = false, message = "Say which licence to extend." });

            try
            {
                var response = await _httpService.PostAsync<ApiResponseDto<RenewalApplicationDto>>($"/api/licences/{licenceId}/extend", null!);
                if (response is not { Success: true } || response.Data == null)
                    return Json(new { success = false, message = response?.Message ?? "The extension could not be started." });
                var data = response.Data;
                return Json(new
                {
                    success = true,
                    message = response.Message,
                    url = InstructionsController.Before(_configuration, Url, data.FormDefinitionId, InstructionKinds.Extension,
                        $"/Forms/Edit?id={Uri.EscapeDataString(data.FormDefinitionId)}&applicationId={Uri.EscapeDataString(data.ApplicationId)}")
                });
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error starting the extension of licence {LicenceId}", licenceId);
                return Json(new { success = false, message = "Error starting the extension" });
            }
        }

        [HttpPost]
        public async Task<IActionResult> ProcessWorkflowAction([FromBody] ApplicationActionRequestDto request)
        {
            if (request == null)
            {
                return Json(new
                {
                    success = false,
                    message = "Invalid request."
                });
            }
            if (string.IsNullOrWhiteSpace(request.Remarks))
            {
                return Json(new
                {
                    success = false,
                    message = "Remarks are required."
                });
            }
            var response = await _httpService.PostAsync<ApiResponseDto<bool>>($"/api/applications/processworkflowaction", request);
            return Json(new
            {
                success = response?.Success ?? false,
                message = response?.Message
            });
        }
        public async Task<IActionResult> Details(Guid id)
        {
            try
            {
                var application = await _httpService.GetAsync<ApplicationDto>($"/api/applications/getapplicationById/{id}");
                return View(application);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error loading application {ApplicationId}", id);
                TempData["Error"] = "Error loading application";
                return RedirectToAction("Index");
            }
        }

        [HttpGet]
        public async Task<IActionResult> GetApplication(Guid id)
        {
            try
            {
                var application = await _httpService.GetAsync<ApplicationDto>($"/api/applications/getapplicationById/{id}");
                return Json(new { success = true, data = application });
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error loading application {ApplicationId}", id);
                return Json(new { success = false, message = "Error loading application" });
            }
        }

        [HttpPost]
        public async Task<IActionResult> Cancel(Guid id)
        {
            try
            {
                await _httpService.PostAsync<object>($"/api/applications/cancel/{id}", null);
                return Json(new { success = true });
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error cancelling application {ApplicationId}", id);
                return Json(new { success = false, message = "Error cancelling application" });
            }
        }

        [HttpPost]
        public async Task<IActionResult> ToggleDead(string id)
        {
            try
            {
                var response = await _httpService.PostAsync<ApiResponseDto<string>>($"/api/applications/toggle-dead/{id}", null!);
                return Json(new { success = response?.Success, message = response?.Message });
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error changing application dead status {ApplicationId}", id);
                return Json(new { success = false, message = "Error changing dead status" });
            }
        }

    }
}

