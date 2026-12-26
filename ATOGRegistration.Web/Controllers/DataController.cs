using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using ATOGRegistration.Application.DTOs;
using ATOGRegistration.Application.DTOs.DynamicDashboard;
using ATOGRegistration.Application.Interfaces;
//using ATOGRegistration.DynamicDashboard.Contracts.Response;
using ATOGRegistration.DynamicDashboard.UI.Services.Abstractions;
using ATOGRegistration.Http.Abstractions;
using ATOGRegistration.Shared.Models;

namespace ATOGRegistration.Web.Controllers
{
    //[Authorize]
    public class DataController : Controller
    {
        private readonly IHttpService _httpService;
        private readonly ILogger<DataController> _logger;


        public DataController(
            IHttpService httpService, ILogger<DataController> logger)
        {
            _httpService = httpService;
            _logger = logger;
        }

        [HttpGet]
        public async Task<IActionResult> GetApplications()
        {
            try
            {
                var url = "api/dashboarddata/applications" + Request.QueryString;
                var response = await _httpService.GetAsync<ApiResponseDto<PaginatedResult<BeneficiaryDetailListItem>>>(url);

                object result;
                if (response is not null && response.Success)
                {
                    result = new { success = true, data = response.Data };
                }
                else
                {
                    result = new { success = false, message = response?.Message ?? "Cannot load resource" };
                }
                return Json(result);
            }
            catch (Exception ex)
            {
                throw;

            }
        }

        [HttpGet]
        public async Task<IActionResult> GetAnalytics()
        {
            var stopwatch = System.Diagnostics.Stopwatch.StartNew();

            var url = "api/dashboarddata/analytics" + Request.QueryString;

            _logger.LogInformation("GetAnalytics started: {Url}", url);

            try
            {
                var response = await _httpService.GetAsync<
                    ApiResponseDto<object>>(url);

                _logger.LogInformation(
                    "GetAnalytics HTTP request completed in {Elapsed} ms",
                    stopwatch.ElapsedMilliseconds);

                if (response is not null && response.Success)
                {
                    return Json(new
                    {
                        success = true,
                        data = response.Data
                    });
                }

                return Json(new
                {
                    success = false,
                    message = response?.Message ?? "Cannot load resource"
                });
            }
            catch (Exception ex)
            {
                _logger.LogError(ex,
                    "GetAnalytics failed after {Elapsed} ms",
                    stopwatch.ElapsedMilliseconds);

                throw;
            }
        }

        [HttpGet]
        public async Task<IActionResult> GetDistrictWiseProgress()
        {
            var url = "api/dashboarddata/district-progress" + Request.QueryString;
            var response = await _httpService.GetAsync<
                ApiResponseDto<object>>(url);

            object result;
            if (response is not null && response.Success)
            {
                result = new { success = true, data = response.Data };
            }
            else
            {
                result = new { success = false, message = response?.Message ?? "Cannot load resource" };
            }

            return Json(result);
        }

        [HttpGet]
        public async Task<IActionResult> GetCaregiverData()
        {
            var url = "api/dashboarddata/caregiver-data" + Request.QueryString;
            var response = await _httpService.GetAsync<
                ApiResponseDto<object>>(url);

            object result;
            if (response is not null && response.Success)
            {
                result = new { success = true, data = response.Data };
            }
            else
            {
                result = new { success = false, message = response?.Message ?? "Cannot load resource" };
            }

            return Json(result);
        }

        public async Task<IActionResult> GetPensionData()
        {
            var url = "api/dashboarddata/pension-enrollment-data" + Request.QueryString;
            var response = await _httpService.GetAsync<
                ApiResponseDto<object>>(url);

            object result;
            if (response is not null && response.Success)
            {
                result = new { success = true, data = response.Data };
            }
            else
            {
                result = new { success = false, message = response?.Message ?? "Cannot load resource" };
            }

            return Json(result);
        }

        public async Task<IActionResult> GetServiceUtilizationData()
        {
            var url = "api/dashboarddata/service-utilization-data" + Request.QueryString;
            var response = await _httpService.GetAsync<
                ApiResponseDto<object>>(url);

            object result;
            if (response is not null && response.Success)
            {
                result = new { success = true, data = response.Data };
            }
            else
            {
                result = new { success = false, message = response?.Message ?? "Cannot load resource" };
            }

            return Json(result);
        }

        public async Task<IActionResult> GetDisabilityDataData()
        {
            var url = "api/dashboarddata/disability-data" + Request.QueryString;
            var response = await _httpService.GetAsync<
                ApiResponseDto<object>>(url);

            object result;
            if (response is not null && response.Success)
            {
                result = new { success = true, data = response.Data };
            }
            else
            {
                result = new { success = false, message = response?.Message ?? "Cannot load resource" };
            }

            return Json(result);
        }


        [HttpGet]
        public async Task<IActionResult> GetDashboardStats()
        {
            var url = "api/dashboarddata/get-dashboard-stats" + Request.QueryString; // Verify this route on your API controller
            var response = await _httpService.GetAsync<ApiResponseDto<object>>(url);

            if (response is not null && response.Success)
            {
                return Json(new { success = true, data = response.Data });
            }

            _logger.LogWarning("GetDashboardStats failed for {Url}: {Message}", url, response?.Message);
            return Json(new { success = false, message = response?.Message ?? "Cannot load resource" });
        }


        public async Task<IActionResult> ExportData([FromServices] IExportService exportService)
        {
            try
            {
                var url = "api/dashboarddata/export-data" + Request.QueryString;

                var response = await _httpService.GetAsync<ApiResponseDto<List<ApplicationExportDto>>>(url);

                _logger.LogInformation(response?.Message ?? "No response");

                if (response is null || !response.Success)
                {
                    return BadRequest(new
                    {
                        success = false,
                        message = response?.Message ?? "Cannot load resource"
                    });
                }

                var fileType = Request.Query["fileType"].ToString()
                    .ToLowerInvariant();
                var fileName = Request.Query["fileName"].ToString() ?? "Applications";

                var data = response.Data!;

                return fileType switch
                {
                    "csv" => File(exportService.GenerateCsv(data),
                        "text/csv; charset=utf-8",
                        $"{fileName}.csv"),

                    "excel" or "" => File(
                        exportService.GenerateExcel(data, "Applications"),
                        "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet",
                        $"{fileName}.xlsx"),

                    _ => BadRequest(new
                    {
                        success = false,
                        message = "Unsupported export format."
                    })
                };
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error exporting application data.");

                return Json(new
                {
                    success = false,
                    message = "An error occurred while exporting data."
                });
            }
        }
    }
}
