using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using ATOGRegistration.Application.DTOs;
using ATOGRegistration.Application.Interfaces;
using ATOGRegistration.Shared.Models;
using ATOGRegistration.Workflow.Interfaces;
using ATOGRegistration.Workflow.Interfaces.Adapters;
using ATOGRegistration.Workflow.Models.Dtos.Adapters;
using ATOGRegistration.Workflow.Models.Dtos.Runtime;
using ATOGRegistration.Workflow.Models.Enums;

namespace ATOGRegistration.Api.Controllers.Workflow
{
    /// <summary>Officer and applicant work on an application: their task and buttons, officer choices, and actions.</summary>
    [Route("api/workflow/tasks")]
    [Authorize]
    public class WorkflowTasksController : WorkflowControllerBase
    {
        private readonly IWorkflowEngine _engine;
        private readonly IWorkflowQueryService _queries;
        private readonly IApplicationWorkflowBridge _bridge;
        private readonly IWorkflowFormCatalog _forms;
        private readonly IJsonBase64ImageProcessor _images;
        private readonly IPaymentGateService _paymentGate;

        public WorkflowTasksController(IWorkflowEngine engine, IWorkflowQueryService queries, IApplicationWorkflowBridge bridge,
            IWorkflowFormCatalog forms, IJsonBase64ImageProcessor images, IPaymentGateService paymentGate, IIPAddressService ipAddressService)
            : base(ipAddressService)
        {
            _engine = engine;
            _queries = queries;
            _bridge = bridge;
            _forms = forms;
            _images = images;
            _paymentGate = paymentGate;
        }

        /// <summary>The task on this application the current user can act on (data is null when none).</summary>
        [HttpGet("subject/{subjectId}")]
        public async Task<IActionResult> ForSubject(string subjectId, CancellationToken cancellationToken)
        {
            if (CurrentUserId == null)
                return Unauthenticated();

            return ToResponse(await _queries.GetActionableTaskAsync(subjectId, CurrentUserId, cancellationToken));
        }

        /// <summary>The workflow panel of a review page for the current user (data is null when not workflow-managed).</summary>
        [HttpGet("subject/{subjectId}/panel")]
        public async Task<IActionResult> Panel(string subjectId, [FromQuery] string? formId)
        {
            if (CurrentUserId == null)
                return Unauthenticated();

            var result = await _bridge.GetPanelAsync(subjectId, formId, CurrentUserId);
            return result.IsSuccess
                ? Ok(ApiResponseDto<WorkflowPanelDto?>.Ok(result.Data))
                : BadRequest(ApiResponseDto<WorkflowPanelDto?>.Error(result.Message ?? "The workflow could not be loaded."));
        }

        /// <summary>After-end actions (reject/cancel) the current user may take on a finished application.</summary>
        [HttpGet("subject/{subjectId}/end-actions")]
        public async Task<IActionResult> EndActions(string subjectId, CancellationToken cancellationToken)
        {
            if (CurrentUserId == null)
                return Unauthenticated();

            return Ok(ApiResponseDto<IReadOnlyList<AvailableActionDto>>.Ok(await _queries.GetEndActionsAsync(subjectId, CurrentUserId, cancellationToken)));
        }

        [HttpPost("end-action")]
        public async Task<IActionResult> ExecuteEndAction([FromBody] EndActionRequest request, CancellationToken cancellationToken)
        {
            if (CurrentUserId == null)
                return Unauthenticated();

            if (DocumentProblem(request.Document) is { } problem)
                return BadRequest(ApiResponseDto<string>.Error(problem));

            return ToResponse(await _engine.ExecuteEndActionAsync(request, await GetActorAsync(), cancellationToken));
        }

        /// <summary>Takes back an application that is with the applicant (undo a return or hold).</summary>
        [HttpPost("recall")]
        public async Task<IActionResult> Recall([FromBody] RecallRequest request, CancellationToken cancellationToken)
        {
            if (CurrentUserId == null)
                return Unauthenticated();

            return ToResponse(await _engine.RecallAsync(request, await GetActorAsync(), cancellationToken));
        }

        /// <summary>Hands an application waiting at an officer step to another officer (the step's "Reassign" setting).</summary>
        [HttpPost("reassign")]
        public async Task<IActionResult> Reassign([FromBody] ReassignRequest request, CancellationToken cancellationToken)
        {
            if (CurrentUserId == null)
                return Unauthenticated();

            return ToResponse(await _engine.ReassignAsync(request, await GetActorAsync(), cancellationToken));
        }

        /// <summary>A supervisor takes the application from the officer of its step to their own step (the step's "Take back" setting).</summary>
        [HttpPost("take-back")]
        public async Task<IActionResult> TakeBack([FromBody] TakeBackRequest request, CancellationToken cancellationToken)
        {
            if (CurrentUserId == null)
                return Unauthenticated();

            return ToResponse(await _engine.TakeBackAsync(request, await GetActorAsync(), cancellationToken));
        }

        /// <summary>The current user's bookings (inspections, visits…) from <paramref name="from"/> (default today) for <paramref name="days"/> days.</summary>
        [HttpGet("appointments")]
        public async Task<IActionResult> Appointments([FromQuery] DateTime? from, [FromQuery] int? days, CancellationToken cancellationToken)
        {
            if (CurrentUserId == null)
                return Unauthenticated();

            var start = (from ?? DateTime.Today).Date;
            return Ok(ApiResponseDto<IReadOnlyList<AppointmentDto>>.Ok(await _queries.GetAppointmentsAsync(new AppointmentQuery
            {
                OfficerId = CurrentUserId,
                From = start,
                To = start.AddDays(Math.Clamp(days ?? 31, 1, 366))
            }, cancellationToken)));
        }

        /// <summary>The bookings made for an application (for the officers who can see its workflow).</summary>
        [HttpGet("subject/{subjectId}/appointments")]
        public async Task<IActionResult> SubjectAppointments(string subjectId, CancellationToken cancellationToken)
        {
            if (CurrentUserId == null)
                return Unauthenticated();

            return Ok(ApiResponseDto<IReadOnlyList<AppointmentDto>>.Ok(await _queries.GetAppointmentsAsync(new AppointmentQuery
            {
                SubjectId = subjectId,
                IncludeCancelled = true
            }, cancellationToken)));
        }

        /// <summary>Officers the current user may reassign this application to.</summary>
        [HttpGet("subject/{subjectId}/reassign-candidates")]
        public async Task<IActionResult> ReassignCandidates(string subjectId, CancellationToken cancellationToken)
        {
            if (CurrentUserId == null)
                return Unauthenticated();

            return ToResponse(await _queries.GetReassignCandidatesAsync(subjectId, CurrentUserId, cancellationToken));
        }

        [HttpGet("{taskId:guid}/candidates/{actionKey}")]
        public async Task<IActionResult> Candidates(Guid taskId, string actionKey, CancellationToken cancellationToken)
        {
            if (CurrentUserId == null)
                return Unauthenticated();

            return ToResponse(await _queries.GetActionCandidatesAsync(taskId, actionKey, CurrentUserId, cancellationToken));
        }

        /// <summary>Officers the user may pick for the next step of a button (for send to step: ?targetNodeId= the chosen step).</summary>
        [HttpGet("{taskId:guid}/next-officers/{actionKey}")]
        public async Task<IActionResult> NextOfficers(Guid taskId, string actionKey, [FromQuery] string? targetNodeId, CancellationToken cancellationToken)
        {
            if (CurrentUserId == null)
                return Unauthenticated();

            return ToResponse(await _queries.GetNextOfficerCandidatesAsync(taskId, actionKey, targetNodeId, CurrentUserId, cancellationToken));
        }

        // ------------------------------------------------------------------ transfers waiting for approval

        /// <summary>The application's transfer waiting for approval and the last decided ones (CanDecide for the user).</summary>
        [HttpGet("subject/{subjectId}/transfers")]
        public async Task<IActionResult> Transfers(string subjectId, CancellationToken cancellationToken)
        {
            if (CurrentUserId == null)
                return Unauthenticated();
            return Ok(ApiResponseDto<IReadOnlyList<TransferRequestDto>>.Ok(await _queries.GetTransferRequestsAsync(subjectId, CurrentUserId, cancellationToken)));
        }

        /// <summary>Transfers the current user may approve or reject.</summary>
        [HttpGet("transfers/awaiting")]
        public async Task<IActionResult> TransfersAwaiting(CancellationToken cancellationToken)
        {
            if (CurrentUserId == null)
                return Unauthenticated();
            return Ok(ApiResponseDto<IReadOnlyList<TransferRequestDto>>.Ok(await _queries.GetTransfersAwaitingAsync(CurrentUserId, cancellationToken)));
        }

        /// <summary>When the officer picks the transfer's approver: who may approve it.</summary>
        [HttpGet("{taskId:guid}/transfer-approvers/{actionKey}")]
        public async Task<IActionResult> TransferApprovers(Guid taskId, string actionKey, CancellationToken cancellationToken)
        {
            if (CurrentUserId == null)
                return Unauthenticated();
            return ToResponse(await _queries.GetTransferApproversAsync(taskId, actionKey, CurrentUserId, cancellationToken));
        }

        /// <summary>Approves (the transfer is carried out) or rejects a transfer waiting for approval.</summary>
        [HttpPost("transfers/decide")]
        public async Task<IActionResult> DecideTransfer([FromBody] DecideTransferRequest request, CancellationToken cancellationToken)
        {
            if (CurrentUserId == null)
                return Unauthenticated();
            return ToResponse(await _engine.DecideTransferAsync(request, await GetActorAsync(), cancellationToken));
        }

        /// <summary>
        /// The transfer dialog's choices of a jurisdiction level: the master's items under the value of a level above it
        /// (the one right above, or <paramref name="parentLevel"/> higher up); with the form, only those that lead to an
        /// answer of each level the form asks below and to a location the application type offers.
        /// </summary>
        [HttpGet("jurisdiction-choices/{levelCode}")]
        public async Task<IActionResult> JurisdictionChoices(string levelCode, [FromQuery] string? parent, [FromQuery] string? parentLevel, [FromQuery] string? formId,
            [FromServices] IWorkflowJurisdictions jurisdictions, CancellationToken cancellationToken) =>
            Ok(ApiResponseDto<IReadOnlyList<LookupItem>>.Ok(await jurisdictions.FormChoicesAsync(levelCode, parentLevel, parent, formId, cancellationToken)));

        /// <summary>Question names and titles of a form, for choosing the fields an applicant may correct.</summary>
        [HttpGet("form-fields/{formId}")]
        public async Task<IActionResult> FormFields(string formId, CancellationToken cancellationToken) =>
            Ok(ApiResponseDto<IReadOnlyList<FormFieldInfo>>.Ok(await _forms.GetFieldsAsync(formId, cancellationToken)));

        /// <summary>Records the officer's check of one uploaded document: { taskId, field, status, remarks }.</summary>
        [HttpPost("document-check")]
        public async Task<IActionResult> CheckDocument([FromBody] RecordDocumentCheckRequest request, CancellationToken cancellationToken)
        {
            if (CurrentUserId == null)
                return Unauthenticated();

            return ToResponse(await _engine.RecordDocumentCheckAsync(request, await GetActorAsync(), cancellationToken));
        }

        /// <summary>Sends the user the one-time code of a button that asks for one: { taskId, actionKey }.</summary>
        [HttpPost("otp")]
        public async Task<IActionResult> RequestOtp([FromBody] RequestActionOtpRequest request, CancellationToken cancellationToken)
        {
            if (CurrentUserId == null)
                return Unauthenticated();

            return ToResponse(await _engine.RequestActionOtpAsync(request, await GetActorAsync(), cancellationToken));
        }

        /// <summary>
        /// Takes one of the signed-in user's buttons on an application by its id (no task id needed): for your own pages
        /// (an officer's custom screen, the applicant's own payment page) that did their work and now move the workflow.
        /// The same checks as pressing the button.
        /// </summary>
        [HttpPost("subject/{subjectId}/action")]
        public async Task<IActionResult> SubjectAction(string subjectId, [FromBody] SubjectActionRequest request, CancellationToken cancellationToken)
        {
            if (CurrentUserId == null)
                return Unauthenticated();
            var task = await _queries.GetActionableTaskAsync(subjectId, CurrentUserId, cancellationToken);
            if (!task.Success || task.Data is not { CanAct: true } detail)
                return BadRequest(ApiResponseDto<string>.Error(task.Message ?? "You have nothing to act on in this application now."));
            return await ExecuteAction(new ExecuteActionRequest
            {
                TaskId = detail.Task.TaskId,
                ActionKey = request.ActionKey,
                Remarks = request.Remarks,
                TargetNodeId = request.TargetNodeId,
                TargetUserId = request.TargetUserId,
                NextOfficerId = request.NextOfficerId,
                StageFormData = request.StageFormData,
                Document = request.Document,
                IdempotencyKey = request.IdempotencyKey
            }, cancellationToken);
        }

        [HttpPost("action")]
        public async Task<IActionResult> ExecuteAction([FromBody] ExecuteActionRequest request, CancellationToken cancellationToken)
        {
            if (CurrentUserId == null)
                return Unauthenticated();

            if (DocumentProblem(request.Document) is { } problem)
                return BadRequest(ApiResponseDto<string>.Error(problem));

            // An applicant's button at their step ("Resubmit without changes", "Acknowledge") skips the form's Submit,
            // so the fee of the step (Admin → Payments → Fee stages) is checked here too
            var task = await _queries.GetTaskAsync(request.TaskId, CurrentUserId, cancellationToken);
            if (task.Success && task.Data!.Task.TaskType == WfTaskType.Applicant
                && await _paymentGate.CheckCanSubmitAsync(null, task.Data.Task.SubjectId, CurrentUserId) is { } feeDue)
                return BadRequest(ApiResponseDto<string>.Error(feeDue));

            // The step form's uploads are stored already; drawn images (e.g. a signature) are saved as files here
            if (!string.IsNullOrWhiteSpace(request.StageFormData) && _images.ContainsBase64Images(request.StageFormData))
                request.StageFormData = await _images.ProcessJsonAsync(request.StageFormData, "forms/stage-forms");

            return ToResponse(await _engine.ExecuteActionAsync(request, await GetActorAsync(), cancellationToken));
        }
    }
}
