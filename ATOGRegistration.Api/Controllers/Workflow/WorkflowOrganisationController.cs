using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using ATOGRegistration.Application.Interfaces;
using ATOGRegistration.Shared.Models;
using ATOGRegistration.Workflow.Interfaces;
using ATOGRegistration.Workflow.Models.Dtos;
using ATOGRegistration.Workflow.Models.Dtos.Directory;

namespace ATOGRegistration.Api.Controllers.Workflow
{
    /// <summary>
    /// Departments / sections, designations and users' postings, used to assign workflow steps on top of role and
    /// jurisdiction. Kept by the workflow for every directory (the sign-on server supplies only users and roles).
    /// </summary>
    [Route("api/workflow/organisation")]
    [Authorize]
    public class WorkflowOrganisationController : WorkflowControllerBase
    {
        private readonly IWorkflowOrganisation _organisation;

        public WorkflowOrganisationController(IWorkflowOrganisation organisation, IIPAddressService ipAddressService)
            : base(ipAddressService)
        {
            _organisation = organisation;
        }

        [HttpGet("units")]
        public async Task<IActionResult> Units([FromQuery] bool includeInactive = true, CancellationToken cancellationToken = default) =>
            Ok(ApiResponseDto<IReadOnlyList<OrgUnitDto>>.Ok(await _organisation.ListUnitsAsync(includeInactive, cancellationToken)));

        [HttpGet("designations")]
        public async Task<IActionResult> Designations([FromQuery] bool includeInactive = true, CancellationToken cancellationToken = default) =>
            Ok(ApiResponseDto<IReadOnlyList<DesignationDto>>.Ok(await _organisation.ListDesignationsAsync(includeInactive, cancellationToken)));

        /// <summary>Copies the departments / sections and designations from the master lists now.</summary>
        [HttpPost("sync")]
        public async Task<IActionResult> Sync(CancellationToken cancellationToken) =>
            ToResponse(await _organisation.SyncFromMastersAsync(cancellationToken));

        /// <summary>Every user with their postings (name, unit, designation or "not mapped" filters).</summary>
        [HttpGet("users")]
        public async Task<IActionResult> Users([FromQuery] PostedUserQuery query, CancellationToken cancellationToken) =>
            Ok(ApiResponseDto<WorkflowPage<PostedUserDto>>.Ok(await _organisation.ListUsersAsync(query, cancellationToken)));

        /// <summary>Quick mapping: sets the primary department / section and/or designation of one or many users.</summary>
        [HttpPost("users/primary-posting")]
        public async Task<IActionResult> SetPrimaryPostings([FromBody] SetPrimaryPostingsRequest request, CancellationToken cancellationToken) =>
            ToResponse(await _organisation.SetPrimaryPostingsAsync(request, CurrentUserId, cancellationToken));

        [HttpGet("postings/{userId}")]
        public async Task<IActionResult> Postings(string userId, CancellationToken cancellationToken) =>
            Ok(ApiResponseDto<IReadOnlyList<UserPostingDto>>.Ok(await _organisation.GetPostingsAsync(userId, cancellationToken)));

        [HttpPost("postings/{userId}/save")]
        public async Task<IActionResult> SavePostings(string userId, [FromBody] SaveUserPostingsRequest request, CancellationToken cancellationToken) =>
            ToResponse(await _organisation.SavePostingsAsync(userId, request, CurrentUserId, cancellationToken));
    }
}
