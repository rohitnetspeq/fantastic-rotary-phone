using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using ATOGRegistration.Api.Controllers.Workflow;
using ATOGRegistration.Application.Interfaces;
using ATOGRegistration.Payment.Interfaces;
using ATOGRegistration.Payment.Models.Dtos;
using ATOGRegistration.Shared.Models;
using ATOGRegistration.Workflow.Interfaces;
using ATOGRegistration.Workflow.Models.Dtos.Runtime;

namespace ATOGRegistration.Api.Controllers.Payments
{
    /// <summary>
    /// "Waive charges" for any service: a workflow "stay" button whose API endpoint is api/payments/waivers/action. The
    /// workflow checks who may press it (the button's step or the Wait for Event step's officers); then the ticked fee
    /// lines that can be waived are waived with the remarks as the order reference (ATOGRegistration.Payment).
    /// </summary>
    [Route("api/payments/waivers")]
    [Authorize]
    public class FeeWaiversController : WorkflowControllerBase
    {
        private readonly IWorkflowEngine _engine;
        private readonly IWorkflowQueryService _queries;
        private readonly IPaymentService _payments;

        public FeeWaiversController(IWorkflowEngine engine, IWorkflowQueryService queries, IPaymentService payments, IIPAddressService ipAddressService)
            : base(ipAddressService)
        {
            _engine = engine;
            _queries = queries;
            _payments = payments;
        }

        public class WaiverActionRequest
        {
            public ExecuteActionRequest Workflow { get; set; } = new();
            public string Purpose { get; set; } = "payment";
            public List<int> RuleIds { get; set; } = new();
            public bool Revoke { get; set; }
        }

        /// <summary>The fee of an application with its lines (which can be waived, which are), for the dialog.</summary>
        [HttpGet("fee/{subjectId}")]
        public async Task<IActionResult> Fee(string subjectId, [FromQuery] string? purpose, CancellationToken cancellationToken)
        {
            if (CurrentUserId == null)
                return Unauthenticated();
            var quote = await _payments.GetQuoteAsync(subjectId, purpose ?? "payment", CurrentUserId, cancellationToken: cancellationToken);
            return quote.Success
                ? Ok(ApiResponseDto<FeeQuoteDto>.Ok(quote.Data))
                : BadRequest(ApiResponseDto<FeeQuoteDto>.Error(quote.Message ?? "The fee could not be loaded."));
        }

        [HttpPost("action")]
        public async Task<IActionResult> Action([FromBody] WaiverActionRequest request, CancellationToken cancellationToken)
        {
            if (CurrentUserId == null)
                return Unauthenticated();
            if (DocumentProblem(request.Workflow.Document) is { } problem)
                return BadRequest(ApiResponseDto<string>.Error(problem));

            var task = await _queries.GetTaskAsync(request.Workflow.TaskId, CurrentUserId, cancellationToken);
            if (!task.Success)
                return ToResponse(task);

            // The waiver is checked first, so the button is not recorded for a waiver that cannot be made
            var waiver = new WaiveFeeRequest
            {
                SubjectId = task.Data!.Task.SubjectId,
                Purpose = request.Purpose,
                RuleIds = request.RuleIds,
                Reason = request.Workflow.Remarks,
                Revoke = request.Revoke,
                ValidateOnly = true
            };
            var check = await _payments.WaiveAsync(waiver, CurrentUserId, cancellationToken);
            if (!check.Success)
                return BadRequest(ApiResponseDto<string>.Error(check.Message ?? "The charges cannot be waived."));

            // The workflow still checks the user, the step and the button
            request.Workflow.FromOwnEndpoint = true;
            var result = await _engine.ExecuteActionAsync(request.Workflow, await GetActorAsync(), cancellationToken);
            if (!result.Success)
                return ToResponse(result);

            waiver.ValidateOnly = false;
            var done = await _payments.WaiveAsync(waiver, CurrentUserId, cancellationToken);
            return done.Success
                ? Ok(ApiResponseDto<FeeQuoteDto>.Ok(done.Data, request.Revoke
                    ? $"Waiver taken back. The fee is now ₹{done.Data!.Total:N2}."
                    : $"Charges waived. The fee is now ₹{done.Data!.Total:N2}."))
                : BadRequest(ApiResponseDto<string>.Error("The action was recorded, but the charges were not waived: " + done.Message));
        }
    }
}
