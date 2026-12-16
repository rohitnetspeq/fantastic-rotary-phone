using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Platform.Application.DTOs;
using Platform.Application.Interfaces;
using Platform.Shared.Models;

namespace Platform.Api.Controllers
{
    [Route("api/[controller]")]
    [ApiController]
    [AllowAnonymous]
    public class OpenInfoController : ControllerBase
    {
        private readonly IOpenInfoService _openInfoService;

        public OpenInfoController(IOpenInfoService openInfoService)
        {
            _openInfoService = openInfoService;
        }

        [HttpGet("logincardinfo")]
        [AllowAnonymous]
        public async Task<IActionResult> GetLoginCardInfo()
        {
            var result = await _openInfoService.GetPublicInfo();
            return result.IsSuccess
                ? Ok(ApiResponseDto<LoginCardInfo>.Ok(result.Data))
                : BadRequest(ApiResponseDto<LoginCardInfo>.Error(result.Message ?? "Some error occurred"));
        }
    }
}
