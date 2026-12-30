using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using ATOGRegistration.Application.Interfaces;
using ATOGRegistration.Shared.Models;
using ATOGRegistration.Workflow.Interfaces;
using ATOGRegistration.Workflow.Models.Dtos.Reports;

namespace ATOGRegistration.Api.Controllers.Workflow
{
    /// <summary>Workflow figures for dashboards.</summary>
    [Route("api/workflow/reports")]
    [Authorize]
    public class WorkflowReportsController : WorkflowControllerBase
    {
        private readonly IWorkflowReportService _reports;

        public WorkflowReportsController(IWorkflowReportService reports, IIPAddressService ipAddressService)
            : base(ipAddressService)
        {
            _reports = reports;
        }

        /// <summary>Filters use the dashboard's names: Service (code), District, Block, From, To (dates).</summary>
        [HttpGet("kpis")]
        public async Task<IActionResult> Kpis([FromQuery] string? service, [FromQuery] long? district, [FromQuery] long? block,
            [FromQuery] DateTime? from, [FromQuery] DateTime? to, CancellationToken cancellationToken)
        {
            var kpis = await _reports.GetKpisAsync(new WorkflowKpiQuery
            {
                ServiceCode = service,
                DistrictID = district,
                BlockID = block,
                From = from,
                To = to
            }, cancellationToken);

            return Ok(ApiResponseDto<WorkflowKpiDto>.Ok(kpis));
        }
    }
}
