using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using ATOGRegistration.Application.DTOs;
using ATOGRegistration.Application.DTOs.Dashboard;
using ATOGRegistration.Application.Interfaces;
using ATOGRegistration.Shared.Models;
using System.Security.Claims;

namespace ATOGRegistration.Api.Controllers
{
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

        /// <summary>How people sign in here: password sign-in on or off (for the login page).</summary>
        [HttpGet("signin-options")]
        [AllowAnonymous]
        public IActionResult SignInOptions() => Ok(ApiResponseDto<SignInOptionsDto>.Ok(new SignInOptionsDto { PasswordSignIn = _sso.PasswordSignIn }));

        /// <summary>Refuses the password calls when every account comes from the single sign-on.</summary>
        private IActionResult? PasswordSignInOff<T>() => _sso.PasswordSignIn ? null
            : BadRequest(ApiResponseDto<T>.Error($"Passwords are not used here. Sign in with {_sso.ProviderName}."));

        /// <summary>
        /// Called by the Web app right after Sikkim GO signed a person in, with Sikkim GO's access token: refreshes them from
        /// the directory, makes their account when they may have one, and answers with their name and roles here.
        /// </summary>
        [HttpPost("sso-session")]
        [Authorize]
        public async Task<IActionResult> SsoSession(CancellationToken cancellationToken)
        {
            // Only Sikkim GO's access tokens (identity built by the "Sso" scheme), not the API's own
            if (User.Identity?.AuthenticationType != "Sso")
                return BadRequest(ApiResponseDto<TokenDto>.Error("A single sign-on token is required."));
            var header = Request.Headers.Authorization.ToString();
            var accessToken = header.StartsWith("Bearer ", StringComparison.OrdinalIgnoreCase) ? header["Bearer ".Length..].Trim() : string.Empty;
            var result = await _sso.StartSessionAsync(User, accessToken, cancellationToken);
            return result.IsSuccess
                ? Ok(ApiResponseDto<TokenDto>.Ok(result.Data))
                : BadRequest(ApiResponseDto<TokenDto>.Error(result.Message ?? "Failed."));
        }

        [HttpPost("login")]
        [AllowAnonymous]
        public async Task<IActionResult> Login([FromBody] LoginDto model)
        {
            if (PasswordSignInOff<TokenDto>() is { } off)
                return off;
            var result = await _accountService.LoginAsync(model);
            if (result.IsSuccess && result.Data != null && !string.IsNullOrWhiteSpace(result.Data.RefreshToken))
            {
                SetRefreshTokenCookie(result.Data.RefreshToken, result.Data.RefreshTokenExpiration ?? DateTime.UtcNow.AddDays(7));
            }
            return result.IsSuccess
            ? Ok(ApiResponseDto<TokenDto>.Ok(result.Data))
            : BadRequest(ApiResponseDto<TokenDto>.Error(result.Message ?? "Failed."));
        }

        [HttpGet("users")]
        [Authorize(Roles = "ATOGRegistration SuperAdmin")]
        public async Task<IActionResult> Users()
        {
            var result = await _accountService.GetUsersAsync();
            return result.IsSuccess
           ? Ok(ApiResponseDto<IEnumerable<UserViewDto>>.Ok(result.Data))
           : BadRequest(ApiResponseDto<IEnumerable<UserViewDto>>.Error(result.Message ?? "Failed."));
        }

        [HttpGet("userbyid/{id}")]
        [Authorize(Roles = "ATOGRegistration SuperAdmin")]
        public async Task<IActionResult> UserByID(string id)
        {
            var result = await _accountService.GetUserByIDAsync(id);
            return result.IsSuccess
           ? Ok(ApiResponseDto<UserViewDto>.Ok(result.Data))
           : BadRequest(ApiResponseDto<UserViewDto>.Error(result.Message ?? "Failed."));
        }

        [HttpPost("changepassword")]
        public async Task<IActionResult> ChangePassword(ChangePasswordDto model)
        {
            if (PasswordSignInOff<string>() is { } off)
                return off;
            var id = User.FindFirstValue(ClaimTypes.NameIdentifier)!;
            var result = await _accountService.ChangePasswordAsync(id, model);
            return result.IsSuccess
               ? Ok(ApiResponseDto<string>.Ok(result.Message ?? "Password updated successfully."))
               : BadRequest(ApiResponseDto<string>.Error(result.Message ?? "Failed."));
        }

        [HttpPost("forgotpassword")]
        [AllowAnonymous]
        public async Task<IActionResult> ForgotPassword([FromBody] ATOGRegistration.Application.DTOs.ForgotPasswordRequest model)
        {
            if (PasswordSignInOff<string>() is { } off)
                return off;
            if (!ModelState.IsValid)
                return BadRequest(ApiResponseDto<string>.Error("Invalid email address"));

            if (string.IsNullOrEmpty(model.Email))
                return BadRequest(ApiResponseDto<string>.Error("Email is required"));

            var result = await _accountService.ForgotPasswordAsync(model);

            if (result.IsSuccess)
            {
                return Ok(ApiResponseDto<string>.Ok(result.Message ?? "Reset link sent to your email. Please check your inbox."));
            }
            else
            {
                return BadRequest(ApiResponseDto<string>.Error(result.Message ?? "Unable to process your request."));
            }
        }

        [HttpPost("resetpassword")]
        [AllowAnonymous]
        public async Task<IActionResult> ResetPassword([FromBody] ResetPasswordRequest model)
        {
            if (PasswordSignInOff<string>() is { } off)
                return off;
            if (!ModelState.IsValid)
                return BadRequest(ApiResponseDto<string>.Error("Invalid request"));

            if (string.IsNullOrEmpty(model.Email) || string.IsNullOrEmpty(model.Token) || string.IsNullOrEmpty(model.NewPassword))
                return BadRequest(ApiResponseDto<string>.Error("Email, token, and new password are required"));

            var result = await _accountService.ResetPasswordAsync(model);

            if (result.IsSuccess)
            {
                return Ok(ApiResponseDto<string>.Ok(result.Message ?? "Password has been reset successfully."));
            }
            else
            {
                return BadRequest(ApiResponseDto<string>.Error(result.Message ?? "Unable to reset password."));
            }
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

        [HttpPost("logout")]
        [HttpPost("revoke-token")]
        [AllowAnonymous]
        public async Task<IActionResult> Logout([FromBody] RevokeTokenRequestDto? model, CancellationToken cancellationToken)
        {
            var refreshToken = GetRefreshTokenFromRequest(model?.RefreshToken);
            var ipAddress = HttpContext.Connection.RemoteIpAddress?.ToString();

            if (!string.IsNullOrWhiteSpace(refreshToken))
            {
                await _accountService.RevokeTokenAsync(refreshToken, ipAddress, cancellationToken);
            }

            DeleteRefreshTokenCookie();
            return Ok(ApiResponseDto<string>.Ok(null, "Logged out successfully."));
        }

        [HttpPost("refresh-token")]
        [AllowAnonymous]
        public async Task<IActionResult> RefreshToken([FromBody] RefreshTokenRequestDto? model, CancellationToken cancellationToken)
        {
            var refreshToken = GetRefreshTokenFromRequest(model?.RefreshToken);
            if (string.IsNullOrWhiteSpace(refreshToken))
            {
                return Unauthorized(ApiResponseDto<TokenDto>.Error("Refresh token was not provided."));
            }

            var ipAddress = HttpContext.Connection.RemoteIpAddress?.ToString();
            var result = await _accountService.RefreshTokenAsync(refreshToken, ipAddress, cancellationToken);

            if (!result.IsSuccess || result.Data == null)
            {
                DeleteRefreshTokenCookie();
                return Unauthorized(ApiResponseDto<TokenDto>.Error(result.Message ?? "Invalid or expired refresh token."));
            }

            if (!string.IsNullOrWhiteSpace(result.Data.RefreshToken))
            {
                SetRefreshTokenCookie(result.Data.RefreshToken, result.Data.RefreshTokenExpiration ?? DateTime.UtcNow.AddDays(7));
            }

            return Ok(ApiResponseDto<TokenDto>.Ok(result.Data, result.Message));
        }

        private void SetRefreshTokenCookie(string rawRefreshToken, DateTime expiresOn)
        {
            var cookieOptions = new CookieOptions
            {
                HttpOnly = true,
                Expires = expiresOn,
                SameSite = SameSiteMode.None,
                Secure = true,
                Path = "/"
            };

            Response.Cookies.Append("refresh_token", rawRefreshToken, cookieOptions);
        }

        private string? GetRefreshTokenFromRequest(string? bodyRefreshToken)
        {
            if (!string.IsNullOrWhiteSpace(bodyRefreshToken))
            {
                return bodyRefreshToken;
            }
            if (Request.Cookies.TryGetValue("refresh_token", out var cookieToken)
                && !string.IsNullOrWhiteSpace(cookieToken))
            {
                return cookieToken;
            }
            return null;
        }

        private void DeleteRefreshTokenCookie()
        {
            var cookieOptions = new CookieOptions
            {
                HttpOnly = true,
                SameSite = SameSiteMode.None,
                Secure = true,
                Path = "/"
            };
            Response.Cookies.Delete("refresh_token", cookieOptions);
        }

    }
}
