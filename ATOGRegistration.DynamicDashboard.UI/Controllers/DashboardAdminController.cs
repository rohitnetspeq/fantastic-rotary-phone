using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using ATOGRegistration.DynamicDashboard.Contracts;
using ATOGRegistration.DynamicDashboard.Contracts.DTOs;
using ATOGRegistration.DynamicDashboard.Contracts.Response;
using ATOGRegistration.DynamicDashboard.Contracts.ViewModels.Dashboard;
using ATOGRegistration.DynamicDashboard.Contracts.ViewModels.Widget;
using ATOGRegistration.DynamicDashboard.UI.Configurations;
using ATOGRegistration.DynamicDashboard.UI.Services.Abstractions;
using ATOGRegistration.Http.Abstractions;
using ATOGRegistration.DynamicDashboard.Contracts.DTOs.DrillDown;
using ATOGRegistration.DynamicDashboard.Contracts.DTOs.Filters;

namespace ATOGRegistration.DynamicDashboard.UI.Controllers
{
    public class DashboardAdminController : DashboardBaseController
    {
        private readonly IDashboardApiClient _dashboardApiClient;
        private readonly IHttpService _httpService;
        private readonly ILogger<DashboardAdminController> _logger;
        private readonly DashboardRoleOptions _roleOptions;
        private readonly IAccessSubjectProvider _accessSubjectProvider;

        public DashboardAdminController(
            IDashboardApiClient dashboardApiClient,
            IHttpService httpService,
            ILogger<DashboardAdminController> logger,
            IOptions<DynamicDashboardUIOptions> options,
            IAccessSubjectProvider accessSubjectProvider)
        {
            _dashboardApiClient = dashboardApiClient;
            _httpService = httpService;
            _logger = logger;
            _roleOptions = options.Value.Roles;
            _accessSubjectProvider = accessSubjectProvider;
        }

        public async Task<IActionResult> Index([FromQuery] FilterQuery query, CancellationToken cancellationToken)
        {
            var response = await _dashboardApiClient.GetDashboardsAsync(query, cancellationToken);

            var payload = response?.Data ??
                PaginatedResult<DashboardViewModel>.Create(
                    Array.Empty<DashboardViewModel>(),
                    0,
                    query.PageNo,
                    query.PageSize);

            return IsAjaxRequest()
                ? PartialView("_pvDashboardListPartial", payload)
                : View(payload);
        }

        public async Task<IActionResult> Create(CancellationToken cancellationToken)
        {
            var model = new DashboardViewModel
            {
                IsActive = true
            };

            ViewBag.AvailableRoles = await _accessSubjectProvider.GetRolesAsync(cancellationToken);

            return PartialView("_pvDashboardForm", model);
        }

        public async Task<IActionResult> Edit(long id, CancellationToken cancellationToken)
        {
            var response = await _dashboardApiClient.GetDashboardAsync(id, cancellationToken);

            if (response == null || !response.Success || response.Data == null)
            {
                return Json(new
                {
                    success = false,
                    message = response?.Message ?? "Dashboard not found."
                });
            }

            var model = response.Data;

            ViewBag.AvailableRoles = await _accessSubjectProvider.GetRolesAsync(cancellationToken);

            return PartialView("_pvDashboardForm", model);
        }

        public async Task<IActionResult> Manage(long id, CancellationToken cancellationToken)
        {
            var response = await _dashboardApiClient.GetDashboardManageAsync(id, cancellationToken);

            if (response == null || !response.Success || response.Data == null)
            {
                _logger.LogWarning(
                    "Unable to load dashboard management page for DashboardID {DashboardID}. Message: {Message}",
                    id,
                    response?.Message);

                return NotFound();
            }

            return View(response.Data);
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Save([FromBody] DashboardViewModel model, CancellationToken cancellationToken)
        {
            if (!ModelState.IsValid)
            {
                ViewBag.AvailableRoles = await _accessSubjectProvider.GetRolesAsync(cancellationToken);
                return PartialView("_pvDashboardForm", model);
            }

            var response = await _dashboardApiClient.SaveDashboardAsync(model, cancellationToken);

            if (response == null || !response.Success)
            {
                ModelState.AddModelError(string.Empty, response?.Message ?? "Error saving dashboard.");

                ViewBag.AvailableRoles = await _accessSubjectProvider.GetRolesAsync(cancellationToken);

                return PartialView("_pvDashboardForm", model);
            }

            return Json(new { success = true });
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> SaveDashboardWidgetConfiguration(DashboardWidgetConfigDto model, CancellationToken cancellationToken)
        {
            var response = await _dashboardApiClient.SaveWidgetConfigAsync(model, cancellationToken);

            return Json(new
            {
                success = response?.Success ?? false,
                message = response?.Message
            });
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> SaveDashboardFilterConfig([FromBody] SaveDashboardFilterConfigDto model, CancellationToken cancellationToken)
        {
            if (!ModelState.IsValid || model is null || model.DashboardID <= 0)
                return Json(new { success = false, message = "Invalid dashboard filter configuration." });

            try
            {
                var response = await _dashboardApiClient.SaveDashboardFilterConfigAsync(model, cancellationToken);

                return Json(new
                {
                    success = response?.Success ?? false,
                    message = response?.Success == true
                        ? "Dashboard filter configuration saved successfully."
                        : response?.Message ?? "Failed to save dashboard filter configuration."
                });
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error saving filter configuration for DashboardID {DashboardID}.", model.DashboardID);

                return Json(new
                {
                    success = false,
                    message = "An unexpected error occurred while saving dashboard filter configuration."
                });
            }
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> AddWidget(long dashboardID, long widgetID, CancellationToken cancellationToken)
        {
            try
            {
                var response = await _dashboardApiClient.AddWidgetAsync(dashboardID, widgetID, cancellationToken);

                if (response == null || !response.Success)
                {
                    return Json(new
                    {
                        success = false,
                        message = response?.Message ?? "Error adding widget."
                    });
                }

                return Json(new
                {
                    success = true,
                    message = "Widget added successfully."
                });
            }
            catch (Exception ex)
            {
                _logger.LogError(
                    ex,
                    "Error adding WidgetID {WidgetID} to DashboardID {DashboardID}.",
                    widgetID,
                    dashboardID);

                return Json(new
                {
                    success = false,
                    message = "An unexpected error occurred while adding the widget."
                });
            }
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> RemoveWidget(long dashboardWidgetID, CancellationToken cancellationToken)
        {
            try
            {
                var response = await _dashboardApiClient.RemoveWidgetAsync(dashboardWidgetID, cancellationToken);

                if (response == null || !response.Success)
                {
                    return Json(new
                    {
                        success = false,
                        message = response?.Message ?? "Error removing widget."
                    });
                }

                return Json(new
                {
                    success = true,
                    message = "Widget removed successfully."
                });
            }
            catch (Exception ex)
            {
                _logger.LogError(
                    ex,
                    "Error removing DashboardWidgetID {DashboardWidgetID}.",
                    dashboardWidgetID);

                return Json(new
                {
                    success = false,
                    message = "An unexpected error occurred while removing the widget."
                });
            }
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> SaveLayout([FromBody] SaveLayoutDto model, CancellationToken cancellationToken)
        {
            if (!ModelState.IsValid)
            {
                return Json(new
                {
                    success = false,
                    message = "Invalid layout data."
                });
            }

            try
            {
                var response = await _dashboardApiClient.SaveDashboardLayoutAsync(model, cancellationToken);

                if (response == null || !response.Success)
                {
                    return Json(new
                    {
                        success = false,
                        message = response?.Message ?? "Error saving layout."
                    });
                }

                return Json(new
                {
                    success = true,
                    message = "Layout saved successfully."
                });
            }
            catch (Exception ex)
            {
                _logger.LogError(
                    ex,
                    "Error saving global layout for DashboardID {DashboardID}.",
                    model.DashboardID);

                return Json(new
                {
                    success = false,
                    message = "An unexpected error occurred while saving the layout."
                });
            }
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> ResolveDrillDown([FromBody] DrillDownRequestDto model, CancellationToken cancellationToken)
        {
            if (!ModelState.IsValid || model is null)
                return Json(ApiResponseDto<WidgetDefinitionDto>.Error("Invalid drill-down request."));

            try
            {
                var response = await _dashboardApiClient.ResolveAdminDrillDownAsync(model, cancellationToken);

                return Json(response ?? ApiResponseDto<WidgetDefinitionDto>.Error("Failed to resolve drill-down target."));
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error resolving admin drill-down for DashboardWidgetID {DashboardWidgetID}.", model.DashboardWidgetID);

                return Json(ApiResponseDto<WidgetDefinitionDto>.Error("An unexpected error occurred while resolving the drill-down target."));
            }
        }

        [HttpGet]
        public async Task<IActionResult> GetDrillDownDashboards(CancellationToken cancellationToken)
        {
            var dashboards = new List<DashboardViewModel>();
            var query = new FilterQuery { PageNo = 1, PageSize = 100 };

            while (true)
            {
                var response = await _dashboardApiClient.GetDashboardsAsync(query, cancellationToken);

                if (response?.Success != true || response.Data == null)
                    return Json(new { success = false, message = response?.Message ?? "Unable to load dashboards." });

                dashboards.AddRange(response.Data.Items.Where(d => d.IsActive));

                if (!response.Data.HasNextPage)
                    break;

                query.PageNo++;
            }

            return Json(new
            {
                success = true,
                data = dashboards.Select(d => new { d.DashboardID, d.DashboardName, d.DisplayName })
            });
        }

        public async Task<IActionResult> GetAvailableWidgets(long dashboardId, CancellationToken cancellationToken)
        {
            var response = await _dashboardApiClient.GetAvailableWidgetsAsync(dashboardId, cancellationToken);

            if (response == null || !response.Success)
            {
                return Json(new
                {
                    success = false,
                    message = response?.Message ?? "Unable to retrieve available widgets."
                });
            }

            return Json(new
            {
                success = true,
                data = response.Data ?? Enumerable.Empty<WidgetViewModel>()
            });
        }
    }
}
