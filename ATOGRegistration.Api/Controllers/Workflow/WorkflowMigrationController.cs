using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using ATOGRegistration.Application.Interfaces;
using ATOGRegistration.Workflow.Interfaces;
using ATOGRegistration.Workflow.Models.Dtos.Migration;

namespace ATOGRegistration.Api.Controllers.Workflow
{
    /// <summary>Moves a service's existing applications onto its published workflow, and applications on older versions to the latest one.</summary>
    [Route("api/workflow/migration")]
    [Authorize]
    public class WorkflowMigrationController : WorkflowControllerBase
    {
        private readonly IWorkflowMigrationService _migration;

        public WorkflowMigrationController(IWorkflowMigrationService migration, IIPAddressService ipAddressService)
            : base(ipAddressService)
        {
            _migration = migration;
        }

        [HttpGet("{serviceId:guid}/overview")]
        public async Task<IActionResult> Overview(Guid serviceId, [FromQuery] string? workflowCode, CancellationToken cancellationToken) =>
            ToResponse(await _migration.GetOverviewAsync(serviceId, workflowCode, cancellationToken));

        [HttpPost("dry-run")]
        public async Task<IActionResult> DryRun([FromBody] MigrationRequest request, CancellationToken cancellationToken) =>
            ToResponse(await _migration.DryRunAsync(request, cancellationToken));

        [HttpPost("execute")]
        public async Task<IActionResult> Execute([FromBody] MigrationRequest request, CancellationToken cancellationToken)
        {
            if (CurrentUserId == null)
                return Unauthenticated();

            return ToResponse(await _migration.ExecuteBatchAsync(request, await GetActorAsync(), cancellationToken));
        }

        /// <summary>Applications on older versions of a workflow, for moving them to the latest published version.</summary>
        [HttpGet("upgrade/{code}/overview")]
        public async Task<IActionResult> UpgradeOverview(string code, CancellationToken cancellationToken) =>
            ToResponse(await _migration.GetUpgradeOverviewAsync(code, cancellationToken));

        [HttpPost("upgrade/execute")]
        public async Task<IActionResult> UpgradeExecute([FromBody] VersionUpgradeRequest request, CancellationToken cancellationToken)
        {
            if (CurrentUserId == null)
                return Unauthenticated();

            return ToResponse(await _migration.UpgradeBatchAsync(request, await GetActorAsync(), cancellationToken));
        }
    }
}
