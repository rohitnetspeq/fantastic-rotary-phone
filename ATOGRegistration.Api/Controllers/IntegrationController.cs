using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using ATOGRegistration.Api.Controllers.Workflow;
using ATOGRegistration.Api.Integration;
using ATOGRegistration.Application.Interfaces;
using ATOGRegistration.Infrastructure.Data;
using ATOGRegistration.Payment.Interfaces;
using ATOGRegistration.Payment.Models.Dtos;
using ATOGRegistration.Shared.Models;
using ATOGRegistration.Workflow.Interfaces;
using ATOGRegistration.Workflow.Models.Dtos;
using ATOGRegistration.Workflow.Models.Dtos.Runtime;
using System.ComponentModel.DataAnnotations;

namespace ATOGRegistration.Api.Controllers
{
    /// <summary>
    /// For the services' own code, server to server (callbacks of their own payment pages, background jobs, other
    /// systems), with an integration key (header X-Integration-Key; section "Integrations"): record a payment they
    /// took, start the workflow of an application they submitted, report an event, take a step's button on behalf of
    /// an officer, read where an application is. The workflow and the payment module apply all their own rules.
    /// </summary>
    [Route("api/integration")]
    [AllowAnonymous]
    public class IntegrationController : WorkflowControllerBase
    {
        private readonly IPaymentService _payments;
        private readonly IWorkflowEngine _engine;
        private readonly IWorkflowQueryService _queries;
        private readonly IApplicationWorkflowBridge _bridge;
        private readonly ApplicationDbContext _db;
        private readonly IIPAddressService _ip;
        private readonly ILogger<IntegrationController> _logger;

        public IntegrationController(IPaymentService payments, IWorkflowEngine engine, IWorkflowQueryService queries, IApplicationWorkflowBridge bridge,
            ApplicationDbContext db, IIPAddressService ip, ILogger<IntegrationController> logger) : base(ip)
        {
            _payments = payments;
            _engine = engine;
            _queries = queries;
            _bridge = bridge;
            _db = db;
            _ip = ip;
            _logger = logger;
        }

        private string Integration => HttpContext.Items[IntegrationKeyAttribute.ItemName] as string ?? "integration";

        private WorkflowActor SystemActor => new() { UserId = null, DisplayName = Integration };

        private Task<string?> ApplicantAsync(string subjectId) =>
            _db.utblFormBuilderApplications.AsNoTracking().Where(a => a.Id == subjectId).Select(a => a.CreatedById).FirstOrDefaultAsync();

        /// <summary>
        /// A payment the service's own code took (own gateway page or SDK, CSC wallet…), by its own payment code: sent again
        /// it updates it (pending → success); a success is final and settles the fee everywhere (fee checks, receipts,
        /// the workflow's Wait for Event, pay &amp; submit, licences recorded on payment).
        /// </summary>
        [HttpPost("payments")]
        [IntegrationKey("payments")]
        public async Task<IActionResult> RecordPayment([FromBody] RecordExternalPaymentRequest request, CancellationToken cancellationToken)
        {
            if (string.IsNullOrWhiteSpace(request.PayerUserId) && !string.IsNullOrWhiteSpace(request.SubjectId))
                request.PayerUserId = await ApplicantAsync(request.SubjectId.Trim());
            var result = await _payments.RecordExternalAsync(request, "integration:" + Integration, cancellationToken);
            return result.Success
                ? Ok(ApiResponseDto<TransactionDto>.Ok(result.Data!))
                : BadRequest(ApiResponseDto<TransactionDto>.Error(result.Message ?? "The payment could not be recorded."));
        }

        /// <summary>
        /// The service's own code assesses an application's fee (its own assessment page, a rule engine, another system):
        /// the charges replace the fee until it is assessed again (or <c>recalculate</c> takes it back to its fee lines).
        /// Refused once paid or while a bank receipt for it awaits verification. GET returns the fee as it is now.
        /// </summary>
        [HttpPost("payments/assessment")]
        [IntegrationKey("payments")]
        public async Task<IActionResult> Assess([FromBody] SaveFeeAssessmentRequest request, CancellationToken cancellationToken)
        {
            request.Source = "integration";
            request.Allowed = null;
            var result = await _payments.SaveAssessmentAsync(request, Integration, cancellationToken);
            return result.Success
                ? Ok(ApiResponseDto<FeeAssessmentDto>.Ok(result.Data!))
                : BadRequest(ApiResponseDto<FeeAssessmentDto>.Error(result.Message ?? "The fee could not be assessed."));
        }

        [HttpGet("payments/assessment")]
        [IntegrationKey("payments")]
        public async Task<IActionResult> Assessment([FromQuery, Required] string subjectId, [FromQuery] string? purpose, CancellationToken cancellationToken)
        {
            var result = await _payments.GetAssessmentAsync(subjectId, purpose ?? "payment", Integration, cancellationToken: cancellationToken);
            return result.Success
                ? Ok(ApiResponseDto<FeeAssessmentDto>.Ok(result.Data!))
                : BadRequest(ApiResponseDto<FeeAssessmentDto>.Error(result.Message ?? "The fee was not found."));
        }

        /// <summary>
        /// The service's own code submitted (or resubmitted) the application: the workflow starts, or the applicant's
        /// correction goes back to the officer, exactly as a submit on the form does.
        /// </summary>
        [HttpPost("workflow/submitted")]
        [IntegrationKey("workflow")]
        public async Task<IActionResult> Submitted([FromBody] IntegrationSubjectRequest request)
        {
            var application = await _db.utblFormBuilderApplications.AsNoTracking()
                .Where(a => a.Id == request.SubjectId).Select(a => new { a.Id, a.CreatedById }).FirstOrDefaultAsync();
            var formId = await _db.utblFormBuilderFormSubmissions.AsNoTracking()
                .Where(s => s.ApplicationId == request.SubjectId)
                .OrderByDescending(s => s.LastModifiedOn ?? s.SubmittedOn)
                .Select(s => s.FormDefinitionId).FirstOrDefaultAsync();
            if (application == null || formId == null)
                return NotFound(ApiResponseDto<string>.Error("The application or its form was not found."));
            var result = await _bridge.OnFinalSubmitAsync(application.Id, formId, application.CreatedById ?? string.Empty);
            return result.IsSuccess ? Ok(ApiResponseDto<string>.Ok(null, result.Message)) : BadRequest(ApiResponseDto<string>.Error(result.Message ?? "The workflow could not be started."));
        }

        /// <summary>Something happened outside (an inspection report received, an NOC…): a Wait for Event step waiting for it moves on.</summary>
        [HttpPost("workflow/event")]
        [IntegrationKey("workflow")]
        public async Task<IActionResult> Event([FromBody] EventSignalRequest request, CancellationToken cancellationToken) =>
            ToResponse(await _engine.SignalEventAsync(request, SystemActor, cancellationToken));

        /// <summary>
        /// Takes a button of the application's current step for an officer (or the applicant) the service's own page
        /// acted for: only a button that person may take now, checked as if they pressed it.
        /// </summary>
        [HttpPost("workflow/action")]
        [IntegrationKey("workflow")]
        public async Task<IActionResult> Action([FromBody] IntegrationActionRequest request, CancellationToken cancellationToken)
        {
            var task = await _queries.GetActionableTaskAsync(request.SubjectId, request.ActingUserId, cancellationToken);
            if (!task.Success || task.Data is not { CanAct: true } detail)
                return BadRequest(ApiResponseDto<string>.Error(task.Message ?? "That user has nothing to act on in this application now."));
            if (detail.Actions.All(a => a.Key != request.ActionKey))
                return BadRequest(ApiResponseDto<string>.Error($"'{request.ActionKey}' is not one of that user's buttons on this application now."));

            var name = await _ip.GetProfileNameByUserIdAsync(request.ActingUserId);
            _logger.LogInformation("Integration {Integration} takes {Action} on {Subject} for {User}", Integration, request.ActionKey, request.SubjectId, request.ActingUserId);
            return ToResponse(await _engine.ExecuteActionAsync(new ExecuteActionRequest
            {
                TaskId = detail.Task.TaskId,
                ActionKey = request.ActionKey,
                Remarks = request.Remarks,
                TargetNodeId = request.TargetNodeId,
                TargetUserId = request.TargetUserId,
                NextOfficerId = request.NextOfficerId,
                StageFormData = request.StageFormData,
                IdempotencyKey = request.IdempotencyKey,
                FromOwnEndpoint = true
            }, new WorkflowActor { UserId = request.ActingUserId, DisplayName = name.Data, IPAddress = Integration }, cancellationToken));
        }

        /// <summary>Where the application is: workflow status, step, approval, open tasks.</summary>
        [HttpGet("workflow/{subjectId}")]
        [IntegrationKey("workflow")]
        public async Task<IActionResult> Status(string subjectId, CancellationToken cancellationToken) =>
            ToResponse(await _queries.GetInstanceBySubjectAsync(subjectId, cancellationToken));
    }

    public class IntegrationSubjectRequest
    {
        [Required, StringLength(100)]
        public string SubjectId { get; set; } = string.Empty;
    }

    public class IntegrationActionRequest
    {
        [Required, StringLength(100)]
        public string SubjectId { get; set; } = string.Empty;

        [Required, StringLength(100)]
        public string ActionKey { get; set; } = string.Empty;

        /// <summary>The officer (or applicant) the service's page acted for; the workflow checks they may take the button.</summary>
        [Required, StringLength(450)]
        public string ActingUserId { get; set; } = string.Empty;

        [StringLength(2000)]
        public string? Remarks { get; set; }
        public string? TargetNodeId { get; set; }
        public string? TargetUserId { get; set; }
        public string? NextOfficerId { get; set; }
        public string? StageFormData { get; set; }
        public string? IdempotencyKey { get; set; }
    }
}
