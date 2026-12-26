using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using ATOGRegistration.DynamicDashboard.Contracts;
using ATOGRegistration.DynamicDashboard.Contracts.DTOs.DynamicReport;
using ATOGRegistration.DynamicDashboard.Contracts.Response;
using ATOGRegistration.DynamicDashboard.Contracts.ViewModels.Report;
using ATOGRegistration.DynamicDashboard.Services.Interfaces;

namespace ATOGRegistration.DynamicDashboard.Controllers.API
{
    [ApiController]
    [Authorize]
    [Route("api/admin/reports")]
    public class ReportAdminController : ControllerBase
    {
        private readonly IReportDefinitionService _service;
        private readonly IReportExecutionService _reportExecutionService;

        public ReportAdminController(IReportDefinitionService service, IReportExecutionService reportExecutionService)
        {
            _service = service;
            _reportExecutionService = reportExecutionService;
        }

        [HttpGet]
        public async Task<IActionResult> GetAll(CancellationToken cancellationToken = default)
        {
            var reports = await _service.GetAllAsync(cancellationToken);

            return Ok(ApiResponseDto<IEnumerable<ReportDefinitionViewModel>>.Ok(reports));
        }

        [HttpGet("paged")]
        public async Task<IActionResult> GetPaged([FromQuery] FilterQuery query, CancellationToken cancellationToken = default)
        {
            var reports = await _service.GetPagedAsync(query, cancellationToken);

            return Ok(ApiResponseDto<PaginatedResult<ReportDefinitionViewModel>>.Ok(reports));
        }

        [HttpGet("{reportID:long}")]
        public async Task<IActionResult> GetByID(long reportID, CancellationToken cancellationToken = default)
        {
            var report = await _service.GetByIDAsync(reportID, cancellationToken);

            return report != null
                ? Ok(ApiResponseDto<ReportDefinitionViewModel>.Ok(report))
                : NotFound(ApiResponseDto<ReportDefinitionViewModel>.Error(
                    "Report not found."));
        }

        [HttpPost("save")]
        public async Task<IActionResult> Save([FromBody] ReportDefinitionViewModel model, CancellationToken cancellationToken = default)
        {
            try
            {
                var reportID = await _service.SaveAsync(model, cancellationToken);

                return Ok(ApiResponseDto<long>.Ok(reportID, "Report saved successfully."));
            }
            catch (KeyNotFoundException ex)
            {
                return NotFound(ApiResponseDto<long>.Error(ex.Message));
            }
            catch (ArgumentException ex)
            {
                return BadRequest(ApiResponseDto<long>.Error(ex.Message));
            }
            catch (InvalidOperationException ex)
            {
                return Conflict(ApiResponseDto<long>.Error(ex.Message));
            }
        }

        [HttpPost("{reportID:long}/active")]
        public async Task<IActionResult> SetActive(long reportID, [FromQuery] bool isActive, CancellationToken cancellationToken = default)
        {
            var updated = await _service.SetActiveAsync(reportID, isActive, cancellationToken);

            return updated
                ? Ok(ApiResponseDto<bool>.Ok(
                    true,
                    isActive
                        ? "Report activated successfully."
                        : "Report deactivated successfully."))
                : NotFound(ApiResponseDto<bool>.Error("Report not found."));
        }

        [HttpGet("datasets")]
        public IActionResult GetAvailableDatasets([FromServices] IDataSourceRegistry registry)
        {
            return Ok(ApiResponseDto<IEnumerable<DataSourceDescriptor>>.Ok(registry.GetAvailableDatasets()));
        }

        [HttpPost("Preview")]
        public async Task<IActionResult> Preview([FromBody] ReportPreviewRequest? request, CancellationToken cancellationToken = default)
        {
            if (request == null)
                return BadRequest(ApiResponseDto<object>.Error("Preview request payload is required."));

            try
            {
                var data = await _reportExecutionService.ExecutePreviewAsync(request, cancellationToken);
                return Ok(ApiResponseDto<object>.Ok(data));
            }
            catch (ArgumentException ex)
            {
                return BadRequest(ApiResponseDto<object>.Error(ex.Message));
            }
            catch (KeyNotFoundException ex)
            {
                return NotFound(ApiResponseDto<object>.Error(ex.Message));
            }
            catch (InvalidOperationException ex)
            {
                return BadRequest(ApiResponseDto<object>.Error(ex.Message));
            }
        }
    }
}
