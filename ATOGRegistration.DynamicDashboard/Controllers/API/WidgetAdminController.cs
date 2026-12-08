using Microsoft.AspNetCore.Mvc;
using System.Security.Claims;
using ATOGRegistration.DynamicDashboard.Contracts;
using ATOGRegistration.DynamicDashboard.Contracts.Response;
using ATOGRegistration.DynamicDashboard.Contracts.ViewModels.Widget;
using ATOGRegistration.DynamicDashboard.Services.Interfaces;

namespace ATOGRegistration.DynamicDashboard.Controllers.API
{
    [Route("api/admin/widgets")]
    [ApiController]
    public class WidgetAdminController : ControllerBase
    {
        private readonly IWidgetService _service;

        public WidgetAdminController(IWidgetService service)
        {
            _service = service;
        }

        [HttpGet]
        public async Task<IActionResult> GetAll([FromQuery] FilterQuery query, CancellationToken cancellationToken = default)
        {
            var result = await _service.GetPagedAsync(query, cancellationToken);
            return result.IsSuccess
                ? Ok(ApiResponseDto<PaginatedResult<WidgetViewModel>>.Ok(result))
                : BadRequest(ApiResponseDto<PaginatedResult<WidgetViewModel>>.Error(result.Message ?? "Error getting widgets."));
        }

        [HttpGet("{id:long}")]
        public async Task<IActionResult> Get(long id, CancellationToken cancellationToken = default)
        {
            var result = await _service.GetAsync(id, cancellationToken);
            return result.IsSuccess
                ? Ok(ApiResponseDto<WidgetViewModel>.Ok(result.Data))
                : BadRequest(ApiResponseDto<WidgetViewModel>.Error(result.Message ?? "Error getting widget."));
        }

        [HttpPost("save")]
        public async Task<IActionResult> Save(WidgetViewModel model, CancellationToken cancellationToken = default)
        {
            var result = await _service.SaveAsync(model, UserID, cancellationToken);
            return result.IsSuccess
                ? Ok(ApiResponseDto<string>.Ok("Widget saved successfuly."))
                : BadRequest(ApiResponseDto<string>.Error(result.Message ?? "Error saving widgets."));
        }

        private string UserID => User.FindFirstValue(ClaimTypes.NameIdentifier)
            ?? throw new InvalidOperationException("Authenticated user ID claim is missing.");
    }
}
