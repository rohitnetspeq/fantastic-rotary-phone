using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using ATOGRegistration.Application.Interfaces;
using ATOGRegistration.Shared.Models;
using ATOGRegistration.Workflow.Interfaces;
using ATOGRegistration.Workflow.Models.Dtos.Adapters;
using ATOGRegistration.Workflow.Models.Dtos.Directory;

namespace ATOGRegistration.Api.Controllers.Workflow
{
    /// <summary>
    /// The cascading choices of an application form's jurisdiction questions (any level: District › Office › Location,
    /// Division › Range › Beat, …). Open to applicants: limited to what the form's application type offers.
    /// </summary>
    [Route("api/workflow/jurisdiction-choices")]
    [Authorize]
    public class WorkflowJurisdictionChoicesController : WorkflowControllerBase
    {
        private readonly IWorkflowJurisdictions _jurisdictions;

        public WorkflowJurisdictionChoicesController(IWorkflowJurisdictions jurisdictions, IIPAddressService ipAddressService)
            : base(ipAddressService)
        {
            _jurisdictions = jurisdictions;
        }

        /// <summary>The active jurisdiction levels (any hierarchy), for the form builder's "Choices from master".</summary>
        [HttpGet("levels")]
        public async Task<IActionResult> Levels(CancellationToken cancellationToken) =>
            Ok(ApiResponseDto<IReadOnlyList<JurisdictionLevelDto>>.Ok((await _jurisdictions.ListLevelsAsync(cancellationToken)).Where(l => l.IsActive).ToList()));

        /// <summary>A form question's choices of a jurisdiction level, under the answer it depends on.</summary>
        [HttpGet("levels/{levelCode}")]
        public async Task<IActionResult> LevelChoices(string levelCode, [FromQuery] string? parent, [FromQuery] string? parentLevel, [FromQuery] string? formId,
            CancellationToken cancellationToken) =>
            Ok(ApiResponseDto<IReadOnlyList<LookupItem>>.Ok(await _jurisdictions.FormChoicesAsync(levelCode, parentLevel, parent, formId, cancellationToken)));
    }
}
