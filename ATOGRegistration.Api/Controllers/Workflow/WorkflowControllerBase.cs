using Microsoft.AspNetCore.Mvc;
using ATOGRegistration.Application.Interfaces;
using ATOGRegistration.Shared.Models;
using ATOGRegistration.Workflow.Models.Dtos;
using ATOGRegistration.Workflow.Models.Dtos.Runtime;
using System.Security.Claims;

namespace ATOGRegistration.Api.Controllers.Workflow
{
    /// <summary>Shared plumbing for workflow endpoints: current actor and result → HTTP mapping.</summary>
    [ApiController]
    public abstract class WorkflowControllerBase : ControllerBase
    {
        private readonly IIPAddressService _ipAddressService;

        protected WorkflowControllerBase(IIPAddressService ipAddressService)
        {
            _ipAddressService = ipAddressService;
        }

        protected string? CurrentUserId => User.FindFirst(ClaimTypes.NameIdentifier)?.Value;

        protected async Task<WorkflowActor> GetActorAsync()
        {
            var userId = CurrentUserId;
            var ip = await _ipAddressService.GetIPAddress();
            var name = userId == null ? null : await _ipAddressService.GetProfileNameByUserIdAsync(userId);

            return new WorkflowActor
            {
                UserId = userId,
                DisplayName = name?.Data ?? User.FindFirst(ClaimTypes.Name)?.Value,
                IPAddress = ip.Data
            };
        }

        /// <summary>
        /// Workflow rule failures (not your task, wrong step, validation) are 400 with a message so the UI can show
        /// it; 403 stays reserved for the endpoint permission matrix.
        /// </summary>
        protected IActionResult ToResponse<T>(WorkflowResult<T> result)
        {
            if (result.Success)
                return Ok(ApiResponseDto<T>.Ok(result.Data, result.Message));

            var body = ApiResponseDto<T>.Error(result.Message ?? "The request could not be completed.");
            return result.ErrorCode switch
            {
                WorkflowErrorCode.NotFound => NotFound(body),
                WorkflowErrorCode.Conflict => Conflict(body),
                _ => BadRequest(body)
            };
        }

        protected IActionResult ToResponse(WorkflowResult result)
        {
            if (result.Success)
                return Ok(ApiResponseDto<string>.Ok(null, result.Message));

            var body = ApiResponseDto<string>.Error(result.Message ?? "The request could not be completed.");
            return result.ErrorCode switch
            {
                WorkflowErrorCode.NotFound => NotFound(body),
                WorkflowErrorCode.Conflict => Conflict(body),
                _ => BadRequest(body)
            };
        }

        /// <summary>
        /// Why an attached document cannot be used (not in the uploaded documents folder, or missing), or null. Use it in
        /// your own action endpoints too, before calling the engine.
        /// </summary>
        protected string? DocumentProblem(ActionDocumentRef? document)
        {
            if (document == null)
                return null;
            if (!WorkflowDocuments.IsDocumentPath(document.Path))
                return "The attached document is not valid. Attach it again.";
            var files = HttpContext.RequestServices.GetRequiredService<IFileStorageService>();
            return files.FileExists(document.Path) ? null : "The attached document was not found. Attach it again.";
        }

        protected IActionResult Unauthenticated() =>
            Unauthorized(ApiResponseDto<string>.Error("You must be signed in."));
    }
}
