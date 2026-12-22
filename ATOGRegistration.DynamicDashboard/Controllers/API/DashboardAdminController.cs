using Microsoft.AspNetCore.Mvc;
using System.Security.Claims;
using ATOGRegistration.DynamicDashboard.Contracts;
using ATOGRegistration.DynamicDashboard.Contracts.DTOs;
using ATOGRegistration.DynamicDashboard.Contracts.Response;
using ATOGRegistration.DynamicDashboard.Contracts.ViewModels.Dashboard;
using ATOGRegistration.DynamicDashboard.Contracts.ViewModels.Widget;
using ATOGRegistration.DynamicDashboard.Services.Interfaces;
using ATOGRegistration.DynamicDashboard.Contracts.DTOs.DrillDown;
using ATOGRegistration.DynamicDashboard.Contracts.DTOs.Filters;

namespace ATOGRegistration.DynamicDashboard.Controllers.API
{
    [Route("api/admin/dashboards")]
    [ApiController]
    public class DashboardAdminController : ControllerBase
    {
        private readonly IDashboardService _service;

        public DashboardAdminController(IDashboardService service)
        {
            _service = service;
        }

        [HttpGet]
        public async Task<IActionResult> GetAll([FromQuery] FilterQuery query, CancellationToken cancellationToken = default)
        {
            var result = await _service.GetPagedAsync(query, cancellationToken);
            return result.IsSuccess
                ? Ok(ApiResponseDto<PaginatedResult<DashboardViewModel>>.Ok(result))
                : BadRequest(ApiResponseDto<PaginatedResult<DashboardViewModel>>.Error(result.Message ?? "Error getting dashboards."));
        }

        [HttpGet("{id:long}")]
        public async Task<IActionResult> Get(long id, CancellationToken cancellationToken = default)
        {
            var result = await _service.GetAsync(id, cancellationToken);
            return result.IsSuccess
                ? Ok(ApiResponseDto<DashboardViewModel>.Ok(result.Data))
                : BadRequest(ApiResponseDto<DashboardViewModel>.Error(result.Message ?? "Error getting dashboards."));
        }

        [HttpPost("save")]
        public async Task<IActionResult> Save(DashboardViewModel model, CancellationToken cancellationToken = default)
        {
            var result = await _service.SaveAsync(model, UserID, cancellationToken);
            return result.IsSuccess
                ? Ok(ApiResponseDto<string>.Ok("Dashboard saved successfuly."))
                : BadRequest(ApiResponseDto<string>.Error(result.Message ?? "Error saving dashboards."));
        }

        [HttpGet("{id:long}/manage")]
        public async Task<IActionResult> Manage(long id, CancellationToken cancellationToken = default)
        {
            var result = await _service.GetManageAsync(id, null, cancellationToken);
            return result.IsSuccess
                ? Ok(ApiResponseDto<DashboardManageViewModel>.Ok(result.Data))
                : BadRequest(ApiResponseDto<DashboardManageViewModel>.Error(result.Message ?? "Error getting data."));
        }

        [HttpPost("{id:long}/widgets/{widgetId:long}")]
        public async Task<IActionResult> AddWidget(long id, long widgetId, CancellationToken cancellationToken = default)
        {
            var result = await _service.AddWidgetAsync(id, widgetId, cancellationToken);

            return result.IsSuccess
                ? Ok(ApiResponseDto<string>.Ok("Widget added to dashboard."))
                : BadRequest(ApiResponseDto<string>.Error(result.Message ?? "Error adding widget."));
        }

        [HttpDelete("widgets/{dashboardWidgetId:long}")]
        public async Task<IActionResult> RemoveWidget(long dashboardWidgetId, CancellationToken cancellationToken = default)
        {
            var result = await _service.RemoveWidgetAsync(dashboardWidgetId, cancellationToken);

            return result.IsSuccess
                 ? Ok(ApiResponseDto<string>.Ok("Widget removed from dashboard."))
                 : BadRequest(ApiResponseDto<string>.Error(result.Message ?? "Error removing widget."));
        }

        [HttpGet("{id:long}/available-widgets")]
        public async Task<IActionResult> GetAvailableWidgets(long id, CancellationToken cancellationToken = default)
        {
            var result = await _service.GetAvailableForDashboardAsync(id, cancellationToken);
            return result.IsSuccess
                ? Ok(ApiResponseDto<IEnumerable<WidgetViewModel>>.Ok(result.Data))
                : BadRequest(ApiResponseDto<IEnumerable<WidgetViewModel>>.Error(result.Message ?? "Error retrieving available widgets."));
        }

        [HttpPost("{id:long}/layout")]
        public async Task<IActionResult> SaveLayout(long id, SaveLayoutDto model, CancellationToken cancellationToken = default)
        {
            var result = await _service.SaveLayoutAsync(model, null, cancellationToken);

            return result.IsSuccess
                 ? Ok(ApiResponseDto<string>.Ok("Layout saved successfully."))
                 : BadRequest(ApiResponseDto<string>.Error(result.Message ?? "Error saving layout."));
        }

        [HttpPost("widgets/{dashboardWidgetId}/configuration")]
        public async Task<IActionResult> SaveWidgetConfiguration(long dashboardWidgetId, DashboardWidgetConfigDto model, CancellationToken cancellationToken = default)
        {
            var result = await _service.SaveWidgetConfigAsync(model, UserID, cancellationToken);
            return result.IsSuccess
                ? Ok(ApiResponseDto<string>.Ok("Widget config saved successfuly."))
                : BadRequest(ApiResponseDto<string>.Error(result.Message ?? "Error saving widget config."));
        }

        [HttpPost("filters/configuration")]
        public async Task<IActionResult> SaveDashboardFilterConfig([FromBody] SaveDashboardFilterConfigDto model, CancellationToken cancellationToken = default)
        {
            var result = await _service.SaveDashboardFilterConfigAsync(model, UserID, cancellationToken);

            return result.IsSuccess
                ? Ok(ApiResponseDto<string>.Ok("Dashboard filter configuration saved successfully."))
                : BadRequest(ApiResponseDto<string>.Error(result.Message ?? "Error saving dashboard filter configuration."));
        }

        [HttpPost("drilldown/resolve")]
        public async Task<IActionResult> ResolveDrillDown([FromBody] DrillDownRequestDto model, CancellationToken cancellationToken = default)
        {
            var result = await _service.ResolveAdminDrillDownAsync(model, cancellationToken);

            return result.IsSuccess
                ? Ok(ApiResponseDto<WidgetDefinitionDto>.Ok(result.Data))
                : BadRequest(ApiResponseDto<WidgetDefinitionDto>.Error(result.Message ?? "Failed to resolve drill-down target."));
        }

        private string UserID => User.FindFirstValue(ClaimTypes.NameIdentifier)
            ?? throw new InvalidOperationException("Authenticated user ID claim is missing.");
    }
}
