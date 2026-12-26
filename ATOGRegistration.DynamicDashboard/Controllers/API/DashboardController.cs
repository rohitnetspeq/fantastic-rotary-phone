using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using ATOGRegistration.DynamicDashboard.Contracts.DTOs;
using ATOGRegistration.DynamicDashboard.Contracts.DTOs.DrillDown;
using ATOGRegistration.DynamicDashboard.Contracts.Response;
using ATOGRegistration.DynamicDashboard.Contracts.ViewModels.Dashboard;
using ATOGRegistration.DynamicDashboard.Services;
using ATOGRegistration.DynamicDashboard.Services.Interfaces;
using System.Security.Claims;

namespace ATOGRegistration.DynamicDashboard.Controllers.API
{
    [Route("api/dashboards")]
    [ApiController]
    [Authorize]
    public class DashboardController : ControllerBase
    {
        private readonly IDashboardService _service;

        public DashboardController(IDashboardService service)
        {
            _service = service;
        }


        [HttpGet]
        public async Task<IActionResult> GetUserDashboards(CancellationToken cancellationToken = default)
        {
            var result = await _service.GetUserDashboardListAsync(Roles, cancellationToken);
            return result.IsSuccess
                ? Ok(ApiResponseDto<IEnumerable<DashboardMetadata>>.Ok(result.Data))
                : BadRequest(ApiResponseDto<IEnumerable<DashboardMetadata>>.Error(result.Message ?? "Some error occurred."));
        }

        [HttpGet("default")]
        public async Task<IActionResult> GetDefaultDashboard(CancellationToken cancellationToken = default)
        {
            var result = await _service.GetDefaultDashboardAsync(Roles, UserID, cancellationToken);
            return result.IsSuccess
                ? Ok(ApiResponseDto<DashboardManageViewModel>.Ok(result.Data))
                : BadRequest(ApiResponseDto<DashboardManageViewModel>.Error(result.Message ?? "Some error occurred."));
        }

        [HttpGet("{id}")]
        public async Task<IActionResult> GetUserDashboard(long id, CancellationToken cancellationToken = default)
        {
            var result = await _service.GetUserDashboardAsync(Roles, id, UserID, cancellationToken);
            return result.IsSuccess
                ? Ok(ApiResponseDto<DashboardManageViewModel>.Ok(result.Data))
                : BadRequest(ApiResponseDto<DashboardManageViewModel>.Error(result.Message ?? "Some error occurred."));
        }

        [HttpPost("layout")]
        public async Task<IActionResult> SaveLayout(SaveLayoutDto model, CancellationToken cancellationToken = default)
        {
            var result = await _service.SaveLayoutAsync(model, UserID, cancellationToken);

            return result.IsSuccess
                 ? Ok(ApiResponseDto<string>.Ok("Layout saved successfully."))
                 : BadRequest(ApiResponseDto<string>.Error(result.Message ?? "Error saving layout."));
        }

        // The identity's role claim ("role" for Sikkim GO's claims) and ClaimTypes.Role
        private IEnumerable<string> Roles => User.Claims.Where(x => x.Type == ClaimTypes.Role || x.Type == (User.Identity as ClaimsIdentity)?.RoleClaimType)
            .Select(x => x.Value).Distinct().ToArray();

        [HttpPost("drilldown/resolve")]
        public async Task<IActionResult> ResolveDrillDown([FromBody] DrillDownRequestDto model, CancellationToken cancellationToken = default)
        {
            var result = await _service.ResolveDrillDownAsync(model, Roles, UserID, cancellationToken);

            return result.IsSuccess ? Ok(ApiResponseDto<WidgetDefinitionDto>.Ok(result.Data))
                : BadRequest(
                    ApiResponseDto<WidgetDefinitionDto>.Error(
                        result.Message ??
                        "Failed to resolve drill-down target."));
        }

        private string UserID => User.FindFirstValue(ClaimTypes.NameIdentifier)
            ?? throw new InvalidOperationException("Authenticated user ID claim is missing.");

    }
}
