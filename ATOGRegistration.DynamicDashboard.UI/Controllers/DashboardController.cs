using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Logging;
using ATOGRegistration.DynamicDashboard.Contracts.DTOs;
using ATOGRegistration.DynamicDashboard.Contracts.ViewModels.Dashboard;
using ATOGRegistration.DynamicDashboard.UI.Services.Abstractions;
using ATOGRegistration.DynamicDashboard.Contracts.DTOs.DrillDown;
using ATOGRegistration.DynamicDashboard.Contracts.Response;
using Microsoft.Extensions.Options;
using ATOGRegistration.DynamicDashboard.UI.Configurations;

namespace ATOGRegistration.DynamicDashboard.UI.Controllers
{
    //[Authorize]
    public class DashboardController : DashboardBaseController
    {
        private readonly IDashboardApiClient _dashboardApiClient;
        private readonly ILogger<DashboardController> _logger;
		private readonly DynamicDashboardUIOptions _options;

        public DashboardController(IDashboardApiClient dashboardApiClient, ILogger<DashboardController> logger, IOptions<DynamicDashboardUIOptions> options)
        {
            _dashboardApiClient = dashboardApiClient;
            _logger = logger;
			_options = options.Value;
        }

        public async Task<IActionResult> Index(long? id, CancellationToken cancellationToken)
        {
            var response = id.HasValue
                ? await _dashboardApiClient.GetUserDashboardAsync(id.Value, cancellationToken)
                : await _dashboardApiClient.GetDefaultDashboardAsync(cancellationToken);

            var model = response?.Data ?? new DashboardManageViewModel
            {
                Widgets = new List<DashboardWidgetViewModel>()
            };

            if (response == null || !response.Success)
            {
                _logger.LogWarning(
                    "Failed to load user dashboard. DashboardId: {DashboardId}. Message: {Message}",
                    id,
                    response?.Message);
            }

            ViewData["IsSuperAdmin"] = _options.SuperAdminRoles.Any(role => User.IsInRole(role));

			return View("Index", model);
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
                var result = await _dashboardApiClient.SaveUserLayoutAsync(model, cancellationToken);

                if (result == null || !result.Success)
                {
                    return Json(new
                    {
                        success = false,
                        message = result?.Message ?? "Error saving layout."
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
                _logger.LogError(ex, "Error saving user dashboard layout.");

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
                var result = await _dashboardApiClient.ResolveDrillDownAsync(model, cancellationToken);

                return Json(result ?? ApiResponseDto<WidgetDefinitionDto>.Error("Failed to resolve drill-down target."));
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error resolving drill-down for DashboardWidgetID {DashboardWidgetID}.", model.DashboardWidgetID);

                return Json(ApiResponseDto<WidgetDefinitionDto>.Error("An unexpected error occurred while resolving the drill-down target."));
            }
        }
    }
}
