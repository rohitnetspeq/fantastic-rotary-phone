using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Platform.Application.Interfaces;
using Platform.Shared.Models;
using Platform.Workflow.Interfaces;
using Platform.Workflow.Models.Dtos;
using Platform.Workflow.Models.Dtos.Adapters;
using Platform.Workflow.Models.Dtos.Directory;
using Platform.Workflow.Models.Enums;

namespace Platform.Api.Controllers.Workflow
{
    /// <summary>Users and roles the workflow assigns work to, their districts/blocks/GPUs, and the sign-on sync.</summary>
    [Route("api/workflow/directory")]
    [Authorize]
    public class WorkflowDirectoryController : WorkflowControllerBase
    {
        private readonly IWorkflowDirectoryAdmin _directory;
        private readonly IServiceProvider _services;

        public WorkflowDirectoryController(IWorkflowDirectoryAdmin directory, IServiceProvider services, IIPAddressService ipAddressService)
            : base(ipAddressService)
        {
            _directory = directory;
            _services = services;
        }

        [HttpGet("info")]
        public async Task<IActionResult> Info(CancellationToken cancellationToken) =>
            Ok(ApiResponseDto<DirectoryInfoDto>.Ok(await _directory.GetInfoAsync(cancellationToken)));

        [HttpGet("users")]
        public async Task<IActionResult> ListUsers([FromQuery] DirectoryUserQuery query, CancellationToken cancellationToken) =>
            ToResponse(await _directory.ListUsersAsync(query, cancellationToken));

        [HttpGet("users/{userId}")]
        public async Task<IActionResult> GetUser(string userId, CancellationToken cancellationToken) =>
            ToResponse(await _directory.GetUserAsync(userId, cancellationToken));

        [HttpPost("users/save")]
        public async Task<IActionResult> SaveUser([FromBody] SaveDirectoryUserRequest request, CancellationToken cancellationToken) =>
            ToResponse(await _directory.SaveUserAsync(request, cancellationToken));

        [HttpPost("users/{userId}/roles")]
        public async Task<IActionResult> SetRoles(string userId, [FromBody] SetUserRolesRequest request, CancellationToken cancellationToken) =>
            ToResponse(await _directory.SetUserRolesAsync(userId, request, cancellationToken));

        [HttpGet("roles")]
        public async Task<IActionResult> Roles(CancellationToken cancellationToken) =>
            ToResponse(await _directory.ListRolesAsync(cancellationToken));

        [HttpPost("roles/save")]
        public async Task<IActionResult> SaveRole([FromBody] SaveDirectoryRoleRequest request, CancellationToken cancellationToken) =>
            ToResponse(await _directory.SaveRoleAsync(request, cancellationToken));

        [HttpPost("roles/{id:int}/delete")]
        public async Task<IActionResult> DeleteRole(int id, CancellationToken cancellationToken) =>
            ToResponse(await _directory.DeleteRoleAsync(id, cancellationToken));

        /// <summary>Copies users and roles from the sign-on server now.</summary>
        [HttpPost("sync")]
        public async Task<IActionResult> Sync(CancellationToken cancellationToken)
        {
            if (_services.GetService(typeof(IWorkflowDirectorySync)) is not IWorkflowDirectorySync { IsConfigured: true } sync)
                return ToResponse(WorkflowResult.Fail(WorkflowErrorCode.InvalidState, "No sign-on server is configured for this application."));

            return ToResponse(await sync.SyncAllAsync(CurrentUserId, cancellationToken));
        }
    }
}
