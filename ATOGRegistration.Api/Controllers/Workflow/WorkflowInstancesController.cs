using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using ATOGRegistration.Application.Interfaces;
using ATOGRegistration.Shared.Models;
using ATOGRegistration.Workflow.Interfaces;
using ATOGRegistration.Workflow.Models.Dtos.Runtime;

namespace ATOGRegistration.Api.Controllers.Workflow
{
    /// <summary>Per-application workflow: start, status, timeline, host signals and supervisor overrides.</summary>
    [Route("api/workflow/instances")]
    [Authorize]
    public class WorkflowInstancesController : WorkflowControllerBase
    {
        private readonly IWorkflowEngine _engine;
        private readonly IWorkflowQueryService _queries;
        private readonly ATOGRegistration.Payment.Interfaces.IPaymentService _payments;

        public WorkflowInstancesController(IWorkflowEngine engine, IWorkflowQueryService queries, IIPAddressService ipAddressService,
            ATOGRegistration.Payment.Interfaces.IPaymentService payments)
            : base(ipAddressService)
        {
            _payments = payments;
            _engine = engine;
            _queries = queries;
        }

        [HttpPost("start")]
        public async Task<IActionResult> Start([FromBody] StartWorkflowRequest request, CancellationToken cancellationToken) =>
            ToResponse(await _engine.StartAsync(request.ServiceCode, request.SubjectId, await GetActorAsync(), cancellationToken));

        [HttpGet("subject/{subjectId}")]
        public async Task<IActionResult> GetBySubject(string subjectId, CancellationToken cancellationToken) =>
            ToResponse(await _queries.GetInstanceBySubjectAsync(subjectId, cancellationToken));

        [HttpGet("subject/{subjectId}/timeline")]
        public async Task<IActionResult> Timeline(string subjectId, CancellationToken cancellationToken) =>
            Ok(ApiResponseDto<IReadOnlyList<TimelineEntryDto>>.Ok(await _queries.GetTimelineAsync(subjectId, cancellationToken)));

        /// <summary>
        /// Something outside the workflow happened (payment received, report uploaded…). Send it whenever it happens:
        /// a Wait for Event step waiting for it moves on, otherwise it is remembered for later.
        /// </summary>
        [HttpPost("event")]
        public async Task<IActionResult> SignalEvent([FromBody] EventSignalRequest request, CancellationToken cancellationToken)
        {
            if (await FeeEventAsync(request.SubjectId, request.EventKey, cancellationToken) is { } refused)
                return refused;
            return ToResponse(await _engine.SignalEventAsync(request, await GetActorAsync(), cancellationToken));
        }

        /// <summary>Same as event with eventKey "payment" (kept for existing callers).</summary>
        [HttpPost("payment-completed")]
        public async Task<IActionResult> PaymentCompleted([FromBody] SubjectSignalRequest request, CancellationToken cancellationToken)
        {
            if (await FeeEventAsync(request.SubjectId, "payment", cancellationToken) is { } refused)
                return refused;
            return ToResponse(await _engine.CompletePaymentAsync(request, await GetActorAsync(), cancellationToken));
        }

        /// <summary>
        /// A fee's event (its purpose, or "payment") is reported by the payment module when the fee is paid; with a user's
        /// own login it would let anyone mark their fee paid. Payments taken by a service's own code are recorded with
        /// api/integration/payments, which reports the event.
        /// </summary>
        private async Task<IActionResult?> FeeEventAsync(string subjectId, string? eventKey, CancellationToken cancellationToken)
        {
            if (string.IsNullOrWhiteSpace(eventKey))
                return null;
            var instance = await _queries.GetInstanceBySubjectAsync(subjectId, cancellationToken);
            var fees = instance.Success ? await _payments.GetPayablePurposesAsync(instance.Data!.ServiceCode, cancellationToken) : null;
            var isFee = string.Equals(eventKey, "payment", StringComparison.OrdinalIgnoreCase)
                || (fees != null && fees.Contains(eventKey.Trim(), StringComparer.OrdinalIgnoreCase));
            return isFee
                ? BadRequest(ApiResponseDto<string>.Error("A fee is reported paid by the payment module. A payment your own code took is recorded with api/integration/payments."))
                : null;
        }

        /// <summary>Called by the service's certificate/licence generation screen once the document is generated.</summary>
        [HttpPost("generation-completed")]
        public async Task<IActionResult> GenerationCompleted([FromBody] SubjectSignalRequest request, CancellationToken cancellationToken) =>
            ToResponse(await _engine.CompleteGenerationAsync(request, await GetActorAsync(), cancellationToken));

        [HttpPost("withdraw")]
        public async Task<IActionResult> Withdraw([FromBody] SubjectSignalRequest request, CancellationToken cancellationToken) =>
            ToResponse(await _engine.WithdrawAsync(request, await GetActorAsync(), cancellationToken));

        [HttpPost("admin-move")]
        public async Task<IActionResult> AdminMove([FromBody] AdminMoveRequest request, CancellationToken cancellationToken) =>
            ToResponse(await _engine.AdminMoveAsync(request, await GetActorAsync(), cancellationToken));
    }
}
