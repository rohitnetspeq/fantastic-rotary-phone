using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using ATOGRegistration.Application.DTOs;
using ATOGRegistration.Application.Interfaces;
using ATOGRegistration.Shared.Models;
using System.Security.Claims;

namespace ATOGRegistration.Api.Controllers
{
    /// <summary>Autosaved answers of forms being filled in; every user sees only their own drafts.</summary>
    [Route("api/autosave")]
    [ApiController]
    [Authorize]
    public class FormAutosaveController : ControllerBase
    {
        private readonly IFormAutosaveService _autosave;

        public FormAutosaveController(IFormAutosaveService autosave)
        {
            _autosave = autosave;
        }

        private string UserId => User.FindFirstValue(ClaimTypes.NameIdentifier)!;

        [HttpGet]
        public async Task<IActionResult> Get([FromQuery] DiscardFormAutosaveDto request)
        {
            if (!ModelState.IsValid)
                return BadRequest(ApiResponseDto<FormAutosaveDto?>.Error("The draft key is not valid."));
            return Ok(ApiResponseDto<FormAutosaveDto?>.Ok(await _autosave.GetAsync(UserId, request.Scope)));
        }

        [HttpPost("save")]
        public async Task<IActionResult> Save([FromBody] SaveFormAutosaveDto request)
        {
            if (!ModelState.IsValid)
                return BadRequest(ApiResponseDto<string>.Error("The draft is not valid."));
            var result = await _autosave.SaveAsync(UserId, request.Scope, request.DataJson);
            return result.IsSuccess
                ? Ok(ApiResponseDto<string>.Ok(null, result.Message))
                : BadRequest(ApiResponseDto<string>.Error(result.Message ?? "The draft could not be saved."));
        }

        [HttpPost("discard")]
        public async Task<IActionResult> Discard([FromBody] DiscardFormAutosaveDto request)
        {
            if (!ModelState.IsValid)
                return BadRequest(ApiResponseDto<string>.Error("The draft key is not valid."));
            await _autosave.DiscardAsync(UserId, request.Scope);
            return Ok(ApiResponseDto<string>.Ok(null));
        }
    }
}
