using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using ATOGRegistration.DynamicDashboard.Contracts.Response;
using ATOGRegistration.DynamicDashboard.Contracts.ViewModels.Report;
using ATOGRegistration.DynamicDashboard.Services.Interfaces;

namespace ATOGRegistration.DynamicDashboard.Controllers.API
{
    [Route("api/reports")]
    [ApiController]
    [Authorize]
    public class ReportController : ControllerBase
    {
        private readonly IReportExecutionService _service;
        private readonly IReportDefinitionService _definitionService;

        public ReportController(IReportExecutionService service, IReportDefinitionService definitionService)
        {
            _service = service;
            _definitionService = definitionService;
        }

        [HttpGet]
        public async Task<IActionResult> GetAccessibleReports(CancellationToken cancellationToken = default)
        {
            var reports = await _definitionService.GetAccessibleReportsAsync(cancellationToken);

            return Ok(ApiResponseDto<IEnumerable<ReportMetadata>>.Ok(reports));
        }

        [HttpGet("{reportID:long}")]
        public async Task<IActionResult> GetReport(long reportID, CancellationToken cancellationToken = default)
        {
            var report = await _service.GetReportAsync(reportID, cancellationToken);

            return report != null
                ? Ok(ApiResponseDto<ReportViewModel>.Ok(report))
                : NotFound(ApiResponseDto<ReportViewModel>.Error(
                    "Report not found or you do not have access."));
        }

        [HttpPost("{reportID:long}/execute")]
        public async Task<IActionResult> ExecuteReport(long reportID, [FromBody] MatrixExecutionRequest? request = null, CancellationToken cancellationToken = default)
        {
            try
            {
                var result = await _service.ExecuteReportAsync(reportID, request, cancellationToken);
                return Ok(ApiResponseDto<object>.Ok(result));
            }
            catch (KeyNotFoundException ex)
            {
                return NotFound(ApiResponseDto<object>.Error(ex.Message));
            }
            catch (Exception ex)
            {
                return BadRequest(ApiResponseDto<object>.Error($"Error executing report: {ex.Message}"));
            }
        }
    }
}
