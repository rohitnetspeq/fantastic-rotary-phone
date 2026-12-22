using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using ATOGRegistration.Application.Interfaces;
using ATOGRegistration.Shared.Models;
using ATOGRegistration.Workflow.Interfaces;
using ATOGRegistration.Workflow.Models.Dtos.Definitions;

namespace ATOGRegistration.Api.Controllers.Workflow
{
    /// <summary>Workflow designer: drafts, validation, publishing and versions.</summary>
    [Route("api/workflow/definitions")]
    [Authorize]
    public class WorkflowDefinitionsController : WorkflowControllerBase
    {
        private readonly IWorkflowDefinitionService _definitions;

        public WorkflowDefinitionsController(IWorkflowDefinitionService definitions, IIPAddressService ipAddressService)
            : base(ipAddressService)
        {
            _definitions = definitions;
        }

        [HttpGet("list")]
        public async Task<IActionResult> List(CancellationToken cancellationToken) =>
            Ok(ApiResponseDto<IReadOnlyList<DefinitionSummaryDto>>.Ok(await _definitions.ListAsync(cancellationToken)));

        [HttpGet("{id:guid}")]
        public async Task<IActionResult> Get(Guid id, CancellationToken cancellationToken) =>
            ToResponse(await _definitions.GetAsync(id, cancellationToken));

        [HttpGet("versions/{code}")]
        public async Task<IActionResult> Versions(string code, CancellationToken cancellationToken) =>
            Ok(ApiResponseDto<IReadOnlyList<DefinitionSummaryDto>>.Ok(await _definitions.GetVersionsAsync(code, cancellationToken)));

        [HttpGet("node-types")]
        public IActionResult NodeTypes() =>
            Ok(ApiResponseDto<IReadOnlyList<NodeDescriptor>>.Ok(_definitions.GetNodeTypes()));

        [HttpPost("create")]
        public async Task<IActionResult> Create([FromBody] CreateDefinitionRequest request, CancellationToken cancellationToken) =>
            ToResponse(await _definitions.CreateAsync(request, await GetActorAsync(), cancellationToken));

        [HttpPost("{id:guid}/save")]
        public async Task<IActionResult> SaveDraft(Guid id, [FromBody] SaveDefinitionRequest request, CancellationToken cancellationToken) =>
            ToResponse(await _definitions.SaveDraftAsync(id, request, await GetActorAsync(), cancellationToken));

        [HttpPost("validate")]
        public IActionResult Validate([FromBody] ValidateDefinitionRequest request) =>
            Ok(ApiResponseDto<ValidationResultDto>.Ok(_definitions.Validate(request.DefinitionJson)));

        [HttpPost("{id:guid}/publish")]
        public async Task<IActionResult> Publish(Guid id, CancellationToken cancellationToken) =>
            ToResponse(await _definitions.PublishAsync(id, await GetActorAsync(), cancellationToken));

        [HttpPost("{code}/new-version")]
        public async Task<IActionResult> NewVersion(string code, CancellationToken cancellationToken) =>
            ToResponse(await _definitions.CreateNewVersionAsync(code, await GetActorAsync(), cancellationToken));

        [HttpPost("{id:guid}/delete")]
        public async Task<IActionResult> DeleteVersion(Guid id, CancellationToken cancellationToken) =>
            ToResponse(await _definitions.DeleteVersionAsync(id, cancellationToken));

        [HttpPost("{code}/delete-all")]
        public async Task<IActionResult> Delete(string code, CancellationToken cancellationToken) =>
            ToResponse(await _definitions.DeleteAsync(code, cancellationToken));
    }
}
