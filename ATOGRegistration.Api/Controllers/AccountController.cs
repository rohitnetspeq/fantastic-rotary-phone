using ATOGRegistration.Application.Helpers;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using ATOGRegistration.Application.DTOs;
using ATOGRegistration.Application.DTOs.Dashboard;
using ATOGRegistration.Application.Interfaces;
using ATOGRegistration.Shared.Models;

namespace ATOGRegistration.Api.Controllers
{
    /// <summary>
    /// Sikkim GO signs people in, keeps their passwords and gives their roles: here only the session start and the
    /// directory people and roles for the permission screens. There is no local login, password or token endpoint.
    /// </summary>
    [Route("api/[controller]")]
    [ApiController]
    public class AccountController : ControllerBase
    {
        private readonly IAccountService _accountService;
        private readonly ISsoSessionService _sso;

        public AccountController(IAccountService accountService, ISsoSessionService sso)
        {
            _accountService = accountService;
            _sso = sso;
        }

        /// <summary>
        /// Called by the Web app right after Sikkim GO signed a person in, with Sikkim GO's access token: refreshes them in
        /// the workflow directory and answers with their Sikkim GO profile and roles here (no local account).
        /// </summary>
        [HttpPost("sso-session")]
        [Authorize]
        public async Task<IActionResult> SsoSession(CancellationToken cancellationToken)
        {
            var result = await _sso.StartSessionAsync(User, cancellationToken);
            return result.IsSuccess
                ? Ok(ApiResponseDto<SsoSessionDto>.Ok(result.Data))
                : BadRequest(ApiResponseDto<SsoSessionDto>.Error(result.Message ?? "Failed."));
        }

        [HttpGet("users")]
        [Authorize(Roles = AppRoles.SuperAdmin)]
        public async Task<IActionResult> Users()
        {
            var result = await _accountService.GetUsersAsync();
            return result.IsSuccess
           ? Ok(ApiResponseDto<IEnumerable<UserViewDto>>.Ok(result.Data))
           : BadRequest(ApiResponseDto<IEnumerable<UserViewDto>>.Error(result.Message ?? "Failed."));
        }

        [HttpGet("userbyid/{id}")]
        [Authorize(Roles = AppRoles.SuperAdmin)]
        public async Task<IActionResult> UserByID(string id)
        {
            var result = await _accountService.GetUserByIDAsync(id);
            return result.IsSuccess
           ? Ok(ApiResponseDto<UserViewDto>.Ok(result.Data))
           : BadRequest(ApiResponseDto<UserViewDto>.Error(result.Message ?? "Failed."));
        }

        [HttpGet("roles")]
        [AllowAnonymous]
        public async Task<IActionResult> GetRoles()
        {
            var result = await _accountService.GetRolesAsync();
            return result.IsSuccess
           ? Ok(ApiResponseDto<IEnumerable<RoleViewModel>>.Ok(result.Data))
           : BadRequest(ApiResponseDto<IEnumerable<RoleViewModel>>.Error(result.Message ?? "Failed."));
        }
    }
}
