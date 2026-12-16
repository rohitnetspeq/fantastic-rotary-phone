using Microsoft.AspNetCore.Mvc;
using Platform.Application.DTOs;
using Platform.Application.Interfaces;
using Platform.Shared.Attributes;
using Platform.Shared.Models;
using System.Security.Claims;

namespace Platform.Api.Controllers
{
    /// <summary>Status master (Masters → Application Statuses).</summary>
    [Route("api/[controller]")]
    [ApiController]
    public class ApplicationStatusesController : ControllerBase
    {
        private readonly IApplicationStatusService _statuses;

        public ApplicationStatusesController(
            IApplicationStatusService statuses)
        {
            _statuses = statuses;
        }

        [HttpGet("getAll")]
        [PermissionDisplay("View Application Statuses")]
        public async Task<IActionResult> GetAll() =>
        Ok(ApiResponseDto<IReadOnlyList<ApplicationStatusDto>>.Ok(
        await _statuses.GetAllAsync()));

        [HttpGet("getById/{id:int}")]
        [PermissionDisplay("View Application Status Details")]
        public async Task<IActionResult> GetById(int id)
        {
            var result = await _statuses.GetByIdAsync(id);

            return result.IsSuccess
                ? Ok(ApiResponseDto<ApplicationStatusDto>.Ok(result.Data))
                : NotFound(ApiResponseDto<ApplicationStatusDto>.Error(
                    result.Message ?? "Status not found."));
        }

        [HttpPost("save")]
        [PermissionDisplay("Create or Update Application Status")]
        public async Task<IActionResult> Save([FromBody] ApplicationStatusDto model)
        {
            var result = await _statuses.SaveAsync(
                model,
                User.FindFirstValue(ClaimTypes.NameIdentifier)!);

            return result.IsSuccess
                ? Ok(ApiResponseDto<string>.Ok(null, result.Message))
                : BadRequest(ApiResponseDto<string>.Error(
                    result.Message ?? "Some error occurred"));
        }

        [HttpPost("delete")]
        [PermissionDisplay("Delete Application Status")]
        public async Task<IActionResult> Delete([FromBody] DeleteRequest model)
        {
            var result = await _statuses.DeleteAsync((int)model.Id);

            return result.IsSuccess
                ? Ok(ApiResponseDto<string>.Ok(null, result.Message))
                : BadRequest(ApiResponseDto<string>.Error(
                    result.Message ?? "Some error occurred"));
        }
    }
}
