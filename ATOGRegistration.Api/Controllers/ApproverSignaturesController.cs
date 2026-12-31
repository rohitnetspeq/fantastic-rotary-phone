using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using ATOGRegistration.Application.DTOs;
using ATOGRegistration.Application.Interfaces;
using ATOGRegistration.Shared.Models;
using ATOGRegistration.Workflow.Interfaces;
using ATOGRegistration.Workflow.Models.Dtos.Directory;
using System.Security.Claims;

namespace ATOGRegistration.Api.Controllers
{
    /// <summary>
    /// The signatures and rubber stamps of all approvers, printed on the certificates they finally approve: kept by an
    /// administrator holding ApproverSignatures.Manage (officers do not upload their own).
    /// </summary>
    [Route("api/approver-signatures")]
    [ApiController]
    [Authorize]
    public class ApproverSignaturesController : ControllerBase
    {
        private readonly IUserSignatureService _signatures;
        private readonly IWorkflowDirectoryAdmin _directory;

        public ApproverSignaturesController(IUserSignatureService signatures, IWorkflowDirectoryAdmin directory)
        {
            _signatures = signatures;
            _directory = directory;
        }

        private string AdminId => User.FindFirstValue(ClaimTypes.NameIdentifier) ?? string.Empty;

        /// <summary>The workflow's officers, by name / e-mail and role, with which images each has.</summary>
        [HttpGet]
        public async Task<IActionResult> List([FromQuery] string? search, [FromQuery] string? role, [FromQuery] int pageNumber = 1, CancellationToken cancellationToken = default)
        {
            var users = await _directory.ListUsersAsync(new DirectoryUserQuery { Search = search, Role = role, PageNumber = pageNumber, PageSize = 20 }, cancellationToken);
            if (!users.Success)
                return BadRequest(ApiResponseDto<ApproverSignaturePageDto>.Error(users.Message ?? "The officers could not be listed."));
            var roles = await _directory.ListRolesAsync(cancellationToken);
            var page = users.Data!;
            var uploaded = await _signatures.UploadedAsync(page.Items.Select(u => u.UserId).ToList(), cancellationToken);
            return Ok(ApiResponseDto<ApproverSignaturePageDto>.Ok(new ApproverSignaturePageDto
            {
                Items = page.Items.Select(u => new ApproverSignatureRowDto
                {
                    UserId = u.UserId,
                    Name = u.DisplayName,
                    Email = u.Email,
                    Roles = u.Roles.Select(r => r.Name).ToList(),
                    HasSignature = uploaded.Contains((u.UserId, Domain.Entities.UserSignatureKind.Signature)),
                    HasStamp = uploaded.Contains((u.UserId, Domain.Entities.UserSignatureKind.Stamp))
                }).ToList(),
                Roles = (roles.Data ?? Array.Empty<DirectoryRoleDto>()).Where(r => r.IsActive).Select(r => r.Name).ToList(),
                TotalCount = page.TotalCount,
                PageNumber = page.PageNumber,
                PageSize = page.PageSize
            }));
        }

        [HttpGet("user")]
        public async Task<IActionResult> Get([FromQuery] string userId, CancellationToken cancellationToken)
        {
            var user = await _directory.GetUserAsync(userId, cancellationToken);
            if (!user.Success)
                return NotFound(ApiResponseDto<ApproverSignatureDto>.Error(user.Message ?? "The officer was not found."));
            var images = await _signatures.GetAsync(userId, cancellationToken);
            images.Name = user.Data!.DisplayName;
            images.Email = user.Data.Email;
            return Ok(ApiResponseDto<ApproverSignatureDto>.Ok(images));
        }

        [HttpPost("save")]
        public async Task<IActionResult> Save([FromBody] SaveSignatureDto request, CancellationToken cancellationToken)
        {
            var user = await _directory.GetUserAsync(request.UserId, cancellationToken);
            return ToResponse(user.Success
                ? await _signatures.SaveAsync(request.UserId, request.Kind, request.ImageBase64, AdminId, cancellationToken)
                : Result.Fail(user.Message ?? "The officer was not found."));
        }

        [HttpPost("remove")]
        public async Task<IActionResult> Remove([FromBody] RemoveSignatureDto request, CancellationToken cancellationToken) =>
            ToResponse(await _signatures.RemoveAsync(request.UserId, request.Kind, AdminId, cancellationToken));

        private IActionResult ToResponse(Result result) => result.IsSuccess
            ? Ok(ApiResponseDto<bool>.Ok(true, result.Message))
            : BadRequest(ApiResponseDto<bool>.Error(result.Message ?? "The image could not be saved."));
    }
}
