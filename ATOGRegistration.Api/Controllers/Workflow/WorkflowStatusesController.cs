using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using ATOGRegistration.Application.Interfaces;
using ATOGRegistration.Shared.Models;
using ATOGRegistration.Workflow.Interfaces;
using ATOGRegistration.Workflow.Models.Dtos.Statuses;

namespace ATOGRegistration.Api.Controllers.Workflow
{
    /// <summary>Statuses shown to users: built-in, shared and per service (Admin → Workflows → Statuses).</summary>
    [Route("api/workflow/statuses")]
    [Authorize]
    public class WorkflowStatusesController : WorkflowControllerBase
    {
        private readonly IWorkflowStatusCatalog _statuses;

        public WorkflowStatusesController(IWorkflowStatusCatalog statuses, IIPAddressService ipAddressService)
            : base(ipAddressService)
        {
            _statuses = statuses;
        }

        /// <summary>Every status, or the shared ones plus those of one service.</summary>
        [HttpGet("list")]
        public async Task<IActionResult> List([FromQuery] Guid? serviceId, CancellationToken cancellationToken) =>
            Ok(ApiResponseDto<IReadOnlyList<WorkflowStatusDto>>.Ok(await _statuses.ListAsync(serviceId, cancellationToken: cancellationToken)));

        [HttpGet("{id:int}")]
        public async Task<IActionResult> Get(int id, CancellationToken cancellationToken) =>
            ToResponse(await _statuses.GetAsync(id, cancellationToken));

        [HttpPost("save")]
        public async Task<IActionResult> Save([FromBody] SaveWorkflowStatusRequest request, CancellationToken cancellationToken)
        {
            if (!ModelState.IsValid)
                return BadRequest(ApiResponseDto<string>.Error("Check the name and colour."));
            return ToResponse(await _statuses.SaveAsync(request, CurrentUserId, cancellationToken));
        }

        [HttpPost("{id:int}/delete")]
        public async Task<IActionResult> Delete(int id, CancellationToken cancellationToken) =>
            ToResponse(await _statuses.DeleteAsync(id, cancellationToken));
    }
}
