using ATOGRegistration.Application.Helpers;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using ATOGRegistration.Application.DTOs;
using ATOGRegistration.Http.Abstractions;
using ATOGRegistration.Shared.Models;
using ATOGRegistration.Web.Services.Permission;

namespace ATOGRegistration.Web.Controllers
{
    // The form list key opens the pages; designing, publishing, deleting ... are checked by the API with their own keys
    [Authorize]
    [RequirePermission(PlatformPermissions.FormBuilder)]
    public class FormBuilderController : Controller
    {
        private readonly IHttpService _httpService;
        private readonly ILogger<FormBuilderController> _logger;


        public FormBuilderController(IHttpService httpService, ILogger<FormBuilderController> logger)
        {
            this._httpService = httpService;
            _logger = logger;
        }
        public IActionResult Index()
        {
            return View();
        }

        // Load forms for datatable via AJAX
        [HttpPost]
        public async Task<IActionResult> List([FromBody] PagedRequest request)
        {
            try
            {
                var response = await _httpService.PostAsync<ApiResponseDto<FormPaginatedResult<FormDefinitionDto>>>($"api/formbuilder/list", request);
                if (response?.Success == true)
                    return Json(response.Data);
                return Json(new { success = false, message = response?.Message ?? "Error loading forms" });
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error loading forms");
                return Json(new { success = false, message = "Error loading forms" });
            }
        }


        public IActionResult DesignForm(string? id)
        {
            ViewBag.FormId = id;
            return View();
        }
        // Load form definition for editing
        [HttpGet]
        public async Task<IActionResult> GetForm(string id)
        {
            try
            {
                var response = await _httpService.GetAsync<ApiResponseDto<FormDefinitionDto>>($"api/formbuilder/getbyid/{id}");
                if (response?.Success == true)
                    return Json(response);
                return Json(new { success = false, message = response?.Message ?? "Form not found" });
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error loading form {FormId}", id);
                return Json(new { success = false, message = "Error loading form" });
            }
        }

        // Create new form
        [HttpPost]
        public async Task<IActionResult> Create([FromBody] CreateFormDefinitionDto model)
        {
            try
            {
                if (!ModelState.IsValid)
                {
                    var errors = ModelState.Values.SelectMany(v => v.Errors).Select(e => e.ErrorMessage);
                    _logger.LogWarning("Model validation failed: {Errors}", string.Join(", ", errors));
                    return Json(new { success = false, message = "Validation failed", errors });
                }
                _logger.LogInformation("Creating form: {FormName}", model.Name);
                // Debug: Check if AuthToken cookie exists
                var authToken = Request.Cookies["AuthToken"];
                _logger.LogInformation("AuthToken cookie exists: {Exists}, Value: {Value}", !string.IsNullOrEmpty(authToken), string.IsNullOrEmpty(authToken) ? "NULL" : "EXISTS");
                var response = await _httpService.PostAsync<ApiResponseDto<FormDefinitionDto>>($"api/formbuilder/create", model);
                if (response == null)
                {
                    _logger.LogError("API returned null response");
                    return Json(new { success = false, message = "No response from server" });
                }
                _logger.LogInformation("API response - Success: {Success}, Message: {Message}", response.Success, response.Message);
                if (response.Message.ToString().Contains("Success"))
                    return Json(new { success = true, message = "Form definition created successfully", data = response.Data });
                else
                    return Json(new { success = false, message = response.Message });
                //return Json(response);
            }
            catch (HttpRequestException ex)
            {
                _logger.LogError(ex, "HTTP error creating form: {StatusCode}", ex.StatusCode);
                return Json(new { success = false, message = $"Server error: {ex.Message}" });
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error creating form");
                return Json(new { success = false, message = "Error creating form" });
            }
        }

        // Update existing form
        [HttpPost]
        public async Task<IActionResult> Update(string id, [FromBody] UpdateFormDefinitionDto model)
        {
            try
            {
                if (!ModelState.IsValid)
                {
                    var errors = ModelState.Values.SelectMany(v => v.Errors).Select(e => e.ErrorMessage);
                    return Json(new { success = false, message = "Validation failed", errors });
                }
                //var response = await _httpService.PostAsync<ApiResponseDto<string>>($"api/formbuilder/create", model);
                var response = await _httpService.PutAsync<ApiResponseDto<FormDefinitionDto>>($"api/formbuilder/Update/{id}", model);
                if (response.Message.ToString().Contains("Success"))
                    return Json(new { success = true, message = "Form definition updated successfully" });
                else
                    return Json(new { success = false, message = response.Message });
                //return Json(response);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error updating form {FormId}", id);
                return Json(new { success = false, message = "Error updating form" });
            }
        }

        // Preview form
        [HttpGet]
        public IActionResult Preview(string id)
        {
            if (string.IsNullOrEmpty(id))
            {
                _logger.LogWarning("Preview called without form ID");
                return NotFound("Form ID is required");
            }
            ViewBag.FormId = id;
            return View();
        }

        // Publish form
        // [HttpPost]
        public async Task<IActionResult> Publish(string id)
        {
            try
            {
                var response = await _httpService.PostAsync<ApiResponseDto<FormDefinitionDto>>($"api/formbuilder/publish/{id}", null);
                return Json(response);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error publishing form {FormId}", id);
                return Json(new { success = false, message = "Error publishing form" });
            }
        }

        // Update form status (toggle between Published/Draft)
        [HttpPost]
        public async Task<IActionResult> UpdateStatus(string id, [FromBody] UpdateStatusRequest request)
        {
            try
            {
                // Use the existing Update endpoint with a minimal DTO
                var updateDto = new { Status = request.Status };
                var response = await _httpService.PutAsync<ApiResponseDto<FormDefinitionDto>>($"api/formbuilder/update/{id}", updateDto);
                if (response.Message.ToString().Contains("Success"))
                    return Json(new { success = true, message = "Form status updated successfully" });
                else
                    return Json(new { success = false, message = response.Message });
                //return Json(response);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error updating form status {FormId}", id);
                return Json(new { success = false, message = "Error updating form status" });
            }
        }
        // Delete form
        [HttpPost]
        [Authorize]
        public async Task<IActionResult> Delete(string id)
        {
            try
            {
                var response = await _httpService.DeleteAsync<ApiResponseDto<bool>>($"api/formbuilder/delete/{id}");
                return Json(response);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error deleting form {FormId}", id);
                return Json(new { success = false, message = "Error deleting form" });
            }
        }
        [HttpPost]
        public async Task<IActionResult> SaveSchema(string id, [FromBody] SaveSchemaDto model)
        {
            try
            {
                // API expects just the schemaJson string, not the DTO wrapper
                var response = await _httpService.PostAsync<ApiResponseDto<FormDefinitionDto>>($"api/formbuilder/save-schema/{id}", model.SchemaJson);
                return Json(response);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error saving form schema {FormId}", id);
                return Json(new { success = false, message = "Error saving form" });
            }
        }

        #region Form Version
        [HttpGet]
        public async Task<IActionResult> GetVersionHistory(string id)
        {
            try
            {
                var response = await _httpService
                    .GetAsync<ApiResponseDto<List<FormDefinitionDto>>>(
                        $"api/formbuilder/{id}/versions");
                if (response == null)
                {
                    _logger.LogWarning(
                        "Empty version history response for form {FormId}", id);
                    return Json(new
                    {
                        success = false,
                        message = "No response received from version history API"
                    });
                }

                return Json(response);
            }
            catch (Exception ex)
            {
                _logger.LogError(
                    ex,
                    "Error loading version history for form {FormId}", id);

                return Json(new
                {
                    success = false,
                    message = "Error loading version history"
                });
            }
        }

        // Get specific version
        [HttpGet]
        public async Task<IActionResult> GetVersion(string id, int versionNumber)
        {
            try
            {
                var response = await _httpService.GetAsync<ApiResponseDto<FormVersionDto>>($"api/formbuilder/{id}/versions/{versionNumber}");

                return Json(response);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error loading version {Version} for form {FormId}", versionNumber, id);
                return Json(new { success = false, message = "Error loading version" });
            }
        }

        // Restore version
        [HttpPost]
        public async Task<IActionResult> RestoreVersion(string id, int versionNumber)
        {
            try
            {
                var response = await _httpService.PostAsync<ApiResponseDto<FormDefinitionDto>>($"api/formbuilder/{id}/versions/{versionNumber}/restore", null);

                return Json(response);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error restoring version {Version} for form {FormId}", versionNumber, id);
                return Json(new { success = false, message = "Error restoring version" });
            }
        }

        // Compare versions
        [HttpGet]
        public async Task<IActionResult> CompareVersions(string id, int version1, int version2)
        {
            try
            {
                var response = await _httpService.GetAsync<ApiResponseDto<VersionComparisonDto>>($"api/formbuilder/{id}/versions/compare?version1={version1}&version2={version2}");

                return Json(response);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error comparing versions {V1} and {V2} for form {FormId}", version1, version2, id);
                return Json(new { success = false, message = "Error comparing versions" });
            }
        }
        #endregion
    }
}
