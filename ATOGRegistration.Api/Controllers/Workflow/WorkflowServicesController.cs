using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using ATOGRegistration.Application.Interfaces;
using ATOGRegistration.Shared.Models;
using ATOGRegistration.Workflow.Interfaces;
using ATOGRegistration.Workflow.Interfaces.Adapters;
using ATOGRegistration.Workflow.Models.Dtos.Adapters;
using ATOGRegistration.Workflow.Models.Dtos.Definitions;
using ATOGRegistration.Workflow.Models.Dtos.Statuses;

namespace ATOGRegistration.Api.Controllers.Workflow
{
    /// <summary>Service catalog (form ↔ workflow binding) and the lookups the designer needs.</summary>
    [Route("api/workflow")]
    [Authorize]
    public class WorkflowServicesController : WorkflowControllerBase
    {
        private readonly IWorkflowServiceCatalog _services;
        private readonly IWorkflowDirectory _directory;
        private readonly IWorkflowFormCatalog _forms;
        private readonly IWorkflowStatusCatalog _statuses;
        private readonly IEnumerable<IWorkflowSubjectFields> _subjectFields;
        private readonly IEnumerable<IWorkflowExternalChecks> _externalChecks;

        public WorkflowServicesController(IWorkflowServiceCatalog services, IWorkflowDirectory directory, IWorkflowFormCatalog forms,
            IWorkflowStatusCatalog statuses, IEnumerable<IWorkflowSubjectFields> subjectFields, IIPAddressService ipAddressService,
            IEnumerable<IWorkflowExternalChecks> externalChecks)
            : base(ipAddressService)
        {
            _externalChecks = externalChecks;
            _services = services;
            _directory = directory;
            _forms = forms;
            _statuses = statuses;
            _subjectFields = subjectFields;
        }

        [HttpGet("services/list")]
        public async Task<IActionResult> ListServices(CancellationToken cancellationToken) =>
            Ok(ApiResponseDto<IReadOnlyList<ServiceDto>>.Ok(await _services.ListAsync(cancellationToken)));

        [HttpGet("services/{id:guid}")]
        public async Task<IActionResult> GetService(Guid id, CancellationToken cancellationToken) =>
            ToResponse(await _services.GetAsync(id, cancellationToken));

        [HttpPost("services/create")]
        public async Task<IActionResult> CreateService([FromBody] SaveServiceRequest request, CancellationToken cancellationToken) =>
            ToResponse(await _services.CreateAsync(request, await GetActorAsync(), cancellationToken));

        [HttpPost("services/{id:guid}/update")]
        public async Task<IActionResult> UpdateService(Guid id, [FromBody] SaveServiceRequest request, CancellationToken cancellationToken) =>
            ToResponse(await _services.UpdateAsync(id, request, await GetActorAsync(), cancellationToken));

        [HttpGet("lookups/roles")]
        public async Task<IActionResult> Roles(CancellationToken cancellationToken) =>
            Ok(ApiResponseDto<IReadOnlyList<LookupItem>>.Ok(await _directory.GetRolesAsync(cancellationToken)));

        [HttpGet("lookups/permissions")]
        public async Task<IActionResult> Permissions(CancellationToken cancellationToken) =>
            Ok(ApiResponseDto<IReadOnlyList<LookupItem>>.Ok(await _directory.GetPermissionsAsync(cancellationToken)));

        [HttpGet("lookups/users")]
        public async Task<IActionResult> Users([FromQuery] string? term, CancellationToken cancellationToken) =>
            Ok(ApiResponseDto<IReadOnlyList<WorkflowUser>>.Ok(await _directory.SearchUsersAsync(term ?? string.Empty, 20, cancellationToken)));

        /// <summary>Active statuses a step or action may show (each with its workflow status and service, if any).</summary>
        [HttpGet("lookups/statuses")]
        public async Task<IActionResult> Statuses(CancellationToken cancellationToken) =>
            Ok(ApiResponseDto<IReadOnlyList<WorkflowStatusDto>>.Ok(await _statuses.ListAsync(activeOnly: true, cancellationToken: cancellationToken)));

        /// <summary>Fields of the application record steps and actions may set; locked ones say why. Empty when not allowed.</summary>
        [HttpGet("lookups/subject-fields")]
        public async Task<IActionResult> SubjectFields(CancellationToken cancellationToken)
        {
            var catalog = _subjectFields.FirstOrDefault();
            IReadOnlyList<SubjectFieldInfo> fields = catalog == null ? Array.Empty<SubjectFieldInfo>() : await catalog.GetFieldsAsync(cancellationToken);
            return Ok(ApiResponseDto<IReadOnlyList<SubjectFieldInfo>>.Ok(fields));
        }

        /// <summary>The checks with outside systems set up on this site (code, name), for buttons that run one.</summary>
        [HttpGet("lookups/external-checks")]
        public IActionResult ExternalChecks() =>
            Ok(ApiResponseDto<IReadOnlyList<WorkflowExternalCheckInfo>>.Ok(_externalChecks.FirstOrDefault()?.List() ?? Array.Empty<WorkflowExternalCheckInfo>()));

        [HttpGet("lookups/forms")]
        public async Task<IActionResult> Forms(CancellationToken cancellationToken) =>
            Ok(ApiResponseDto<IReadOnlyList<LookupItem>>.Ok(await _forms.GetFormsAsync(cancellationToken)));

        /// <summary>Report forms officers fill at a step (Review step "Officer fills a form at this step").</summary>
        [HttpGet("lookups/stage-forms")]
        public async Task<IActionResult> StageForms(CancellationToken cancellationToken) =>
            Ok(ApiResponseDto<IReadOnlyList<LookupItem>>.Ok(await _forms.GetStageFormsAsync(cancellationToken)));

        [HttpGet("lookups/forms/{formId}/fields")]
        public async Task<IActionResult> FormFields(string formId, CancellationToken cancellationToken) =>
            Ok(ApiResponseDto<IReadOnlyList<FormFieldInfo>>.Ok(await _forms.GetFieldsAsync(formId, cancellationToken)));
    }
}
