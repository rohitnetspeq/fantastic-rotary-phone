using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using ATOGRegistration.Application.Interfaces;
using ATOGRegistration.Shared.Models;
using ATOGRegistration.Workflow.Interfaces;
using ATOGRegistration.Workflow.Models.Dtos.Runtime;

namespace ATOGRegistration.Api.Controllers.Workflow
{
    /// <summary>
    /// Simple way to run your own code for a button (sample 13): the button's Custom code → API endpoint is
    /// api/land-records/update-database, so the built-in dialog posts here and the workflow refuses the action
    /// anywhere else. Grant LandRecords.UpdateDatabase to the roles that press the button (RO).
    /// </summary>
    [Route("api/land-records")]
    [Authorize]
    public class LandRecordsController : WorkflowControllerBase
    {
        private readonly IWorkflowEngine _engine;
        private readonly IWorkflowQueryService _queries;
        private readonly ILandRecordsService _landRecords;

        public LandRecordsController(IWorkflowEngine engine, IWorkflowQueryService queries, ILandRecordsService landRecords, IIPAddressService ipAddressService)
            : base(ipAddressService)
        {
            _engine = engine;
            _queries = queries;
            _landRecords = landRecords;
        }

        [HttpPost("update-database")]
        public async Task<IActionResult> UpdateDatabase([FromBody] ExecuteActionRequest request, CancellationToken cancellationToken)
        {
            if (CurrentUserId == null)
                return Unauthenticated();
            if (DocumentProblem(request.Document) is { } problem)
                return BadRequest(ApiResponseDto<string>.Error(problem));

            // The application the task belongs to (also: the user may see this task)
            var task = await _queries.GetTaskAsync(request.TaskId, CurrentUserId, cancellationToken);
            if (!task.Success)
                return ToResponse(task);

            // The workflow still checks the user, the step and the button
            request.FromOwnEndpoint = true;
            var actor = await GetActorAsync();
            var result = await _engine.ExecuteActionAsync(request, actor, cancellationToken);
            if (!result.Success)
                return ToResponse(result);

            // Separate DbContexts, no shared transaction: the update is idempotent, so pressing again (or a retry) is safe
            var updated = await _landRecords.UpdateLandRecordsAsync(task.Data!.Task.SubjectId, actor.UserId, actor.DisplayName, "own API endpoint", cancellationToken);
            return updated.IsSuccess
                ? ToResponse(result)
                : BadRequest(ApiResponseDto<string>.Error("The application moved on, but the land records were not updated: " + updated.Message));
        }
    }
}
