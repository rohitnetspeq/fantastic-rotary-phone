using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using ATOGRegistration.Application.DTOs;
using ATOGRegistration.Application.Interfaces;
using ATOGRegistration.Shared.Models;

namespace ATOGRegistration.Api.Controllers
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
