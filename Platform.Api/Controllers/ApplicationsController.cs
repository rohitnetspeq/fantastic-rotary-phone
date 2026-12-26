using Microsoft.AspNetCore.Authorization;
using Platform.Application.Helpers;
using Microsoft.AspNetCore.Mvc;
using Platform.Application.DTOs;
using Platform.Application.Interfaces;
using Platform.Shared.Models;
using System.Security.Claims;

namespace Platform.Api.Controllers
{
    [Route("api/[controller]")]
    [ApiController]
    public class ApplicationsController : ControllerBase
    {
        private readonly IApplicationService _applicationService;
        private readonly ILogger<ApplicationsController> _logger;

        public ApplicationsController(IApplicationService applicationService, ILogger<ApplicationsController> logger)
        {
            _applicationService = applicationService;
            _logger = logger;
        }
        [HttpGet("getapplicationById/{id}")]
        public async Task<ActionResult<ApiResponseDto<ApplicationDto>>> GetApplicationById(string id)
        {
            try
            {
                var result = await _applicationService.GetByIdAsync(id);
                if (!result.IsSuccess)
                    return NotFound(new ApiResponseDto<ApplicationDto> { Success = false, Message = result.Message });

                return Ok(new ApiResponseDto<ApplicationDto> { Success = true, Data = result.Data });
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error retrieving application {Id}", id);
                return StatusCode(500, new ApiResponseDto<ApplicationDto> { Success = false, Message = "An error occurred" });
            }
        }

        [HttpPost("list")]
        public async Task<ActionResult<ApiResponseDto<PaginatedResult<ApplicationListItemDto>>>> GetAll([FromBody] PagedRequest request)
        {
            try
            {
                var result = await _applicationService.GetAllAsync(request);
                if (!result.IsSuccess)
                    return BadRequest(new ApiResponseDto<PaginatedResult<ApplicationListItemDto>> { Success = false, Message = result.Message });

                return Ok(new ApiResponseDto<PaginatedResult<ApplicationListItemDto>> { Success = true, Data = result.Data });
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error retrieving applications");
                return StatusCode(500, new ApiResponseDto<PaginatedResult<ApplicationListItemDto>> { Success = false, Message = "An error occurred" });
            }
        }

        [HttpPost("getapplicationlistbyuser/{userId}")]
        [Authorize]
        [ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
        public async Task<ActionResult<ApiResponseDto<PaginatedResult<ApplicationListItemDto>>>> GetApplicationsListByUser(string userId, [FromBody] ApplicationListRequest request)
        {
            try
            {
                var currentUserId = SsoClaims.UserId(User);
                if (string.IsNullOrWhiteSpace(currentUserId))
                    return Unauthorized();
                if (!string.Equals(userId, currentUserId, StringComparison.Ordinal))
                    return Forbid();
                var result = await _applicationService.GetApplicationsListByUserAsync(currentUserId, request);
                if (!result.IsSuccess)
                    return BadRequest(new ApiResponseDto<PaginatedResult<ApplicationListItemDto>> { Success = false, Message = result.Message });

                return Ok(new ApiResponseDto<PaginatedResult<ApplicationListItemDto>> { Success = true, Data = result.Data });
            }
            catch (DashboardCategoryAccessDeniedException)
            {
                return Forbid();
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error retrieving user applications");
                return StatusCode(500, new ApiResponseDto<PaginatedResult<ApplicationListItemDto>> { Success = false, Message = "An error occurred" });
            }
        }
        [HttpPost("processworkflowaction")]
        //[AllowAnonymous]
        public async Task<ActionResult<ApiResponseDto<bool>>> ProcessWorkflowAction([FromBody] ApplicationActionRequestDto request)
        {
            try
            {
                var userId = User.FindFirst(ClaimTypes.NameIdentifier)?.Value;
                if (string.IsNullOrEmpty(userId))
                    return Unauthorized();
                if (request == null || string.IsNullOrWhiteSpace(request.Remarks))
                {
                    return BadRequest(new ApiResponseDto<bool>
                    {
                        Success = false,
                        Message = "Remarks are required."
                    });
                }
                var result = await _applicationService.ProcessWorkflowActionAsync(request, userId);
                if (!result.IsSuccess)
                    return BadRequest(new ApiResponseDto<bool> { Success = false, Message = result.Message });

                return Ok(new ApiResponseDto<bool> { Success = true, Message = result.Message, Data = result.Data });
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error Application action processed not completed");
                return StatusCode(500, new ApiResponseDto<bool> { Success = false, Message = "An error occurred" });
            }
        }

        [HttpPost("toggle-dead/{id}")]
        public async Task<ActionResult<ApiResponseDto<string>>> ToggleDead(string id)
        {
            try
            {
                var userId = User.FindFirst(ClaimTypes.NameIdentifier)?.Value;
                if (string.IsNullOrEmpty(userId))
                    return Unauthorized();

                var result = await _applicationService.AlterDeadStatusAsync(id, userId);
                if (!result.IsSuccess)
                    return BadRequest(ApiResponseDto<string>.Error(result.Message!));

                return Ok(ApiResponseDto<string>.Ok(result.Message));
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error Application action processed not completed");
                return StatusCode(500, new ApiResponseDto<bool> { Success = false, Message = "An error occurred" });
            }
        }

    }
}

