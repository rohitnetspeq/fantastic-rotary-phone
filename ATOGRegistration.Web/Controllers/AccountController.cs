using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Mvc;
using ATOGRegistration.Application.DTOs;
using ATOGRegistration.Http.Abstractions;
using ATOGRegistration.Shared.Models;
using Microsoft.Extensions.Options;
using ATOGRegistration.Web.Services;
using System.Security.Claims;

namespace ATOGRegistration.Web.Controllers
{
    [Route("[controller]")]
    public class AccountController : Controller
    {
        private readonly IHttpService _httpService;
        private readonly SsoSignInOptions _sso;
        private readonly IConfiguration _configuration;

        public AccountController(IHttpService httpService, IOptions<SsoSignInOptions> sso, IConfiguration configuration)
        {
            _configuration = configuration;
            _httpService = httpService;
            _sso = sso.Value;
        }

        /// <summary>The login page's ways to sign in: Sikkim GO when set up here, password unless the API turned it off.</summary>
        private async Task<bool> LoadProvidersAsync()
        {
            // The API cannot tell (not reachable): the password form only when Sikkim GO is not set up here
            var passwordSignIn = !_sso.IsConfigured;
            try
            {
                passwordSignIn = (await _httpService.GetAsync<ApiResponseDto<SignInOptionsDto>>("api/account/signin-options"))?.Data?.PasswordSignIn ?? passwordSignIn;
            }
            catch (Exception)
            {
                // Keep the default above
            }

            var providers = _sso.IsConfigured
                ? new List<ExternalProviderDto> { new() { Code = SsoSignIn.ProviderValue, Name = _sso.Name } }
                : new List<ExternalProviderDto>();
            ViewBag.ExternalProviders = providers;
            ViewBag.PasswordSignIn = passwordSignIn || providers.Count == 0;
            return passwordSignIn || providers.Count == 0;
        }

        /// <summary>Starts a sign-in at Sikkim GO (OpenID Connect); it sends the person back to /signin-oidc.</summary>
        [HttpGet("signin/sso")]
        [AllowAnonymous]
        public IActionResult SsoSignInStart(string? returnUrl)
        {
            if (!_sso.IsConfigured)
                return RedirectToAction(nameof(Login));
            return Challenge(new AuthenticationProperties
            {
                RedirectUri = Url.Action(nameof(SignedIn), new { returnUrl = Url.IsLocalUrl(returnUrl) ? returnUrl : null })
            }, SsoSignIn.Scheme);
        }

        /// <summary>Where a person lands after signing in: the page they asked for, else their start page.</summary>
        [HttpGet("signed-in")]
        [Authorize]
        public IActionResult SignedIn(string? returnUrl)
        {
            // Signed in with Sikkim GO but no role in this application: Access Denied (Logout is there)
            if (!User.FindAll(ClaimTypes.Role).Any(r => !string.IsNullOrWhiteSpace(r.Value)))
                return RedirectToAction("AccessDenied", "Home");
            if (!string.IsNullOrEmpty(returnUrl))
                return RedirectToLocal(returnUrl);
            return RedirectToLocal(StartPage(User.FindAll(ClaimTypes.Role).Select(r => r.Value)));
        }

        /// <summary>
        /// Where a person goes after signing in when no page was asked for: the first of their roles listed in the Web
        /// app's "StartPages" section ({ "ATOGRegistration SuperAdmin": "/Admin/Masters/Index" }), else "StartPages:Default", else "/".
        /// </summary>
        private string StartPage(IEnumerable<string> roles)
        {
            var pages = _configuration.GetSection("StartPages");
            foreach (var role in roles.Where(r => !string.IsNullOrWhiteSpace(r)))
            {
                var page = pages[role];
                if (!string.IsNullOrWhiteSpace(page) && Url.IsLocalUrl(page))
                    return page;
            }
            var fallback = pages["Default"];
            return !string.IsNullOrWhiteSpace(fallback) && Url.IsLocalUrl(fallback) ? fallback : "/";
        }

        [HttpGet("login")]
        public async Task<IActionResult> Login(string returnUrl, bool signedOut = false)
        {
            ViewBag.ReturnUrl = returnUrl;
            ViewBag.SignedOut = signedOut;
            var passwordSignIn = await LoadProvidersAsync();

            // Sikkim GO is the only way in and Sso:AutoRedirect is on: go straight there, unless the last attempt failed and
            // its message must show, or the person just signed out (going there again would sign them straight back in).
            // Otherwise the page shows the "Sign in with Sikkim GO" button.
            if (!passwordSignIn && _sso.IsConfigured && _sso.AutoRedirect && !signedOut && TempData.Peek("Error") == null)
                return RedirectToAction(nameof(SsoSignInStart), new { returnUrl });
            return View();
        }

        [HttpPost("login")]
        [AllowAnonymous]
        [ValidateAntiForgeryToken]
        public async Task<ActionResult> Login(LoginDto model, string? ReturnUrl = null)
        {
            if (!ModelState.IsValid)
            {
                await LoadProvidersAsync();
                return View(model);
            }

            var result = await _httpService.PostAsync<ApiResponseDto<TokenDto>>($"api/account/login", model);
            if (result != null && result.Success && result.Data != null)
                return await SignInWithAsync(result.Data, ReturnUrl);

            ModelState.AddModelError("", result?.Message ?? "Invalid Login Attempt");
            await LoadProvidersAsync();
            return View(model);
        }

        /// <summary>The cookie session for the API's tokens (a password login), then where the user goes.</summary>
        private async Task<ActionResult> SignInWithAsync(TokenDto token, string? ReturnUrl)
        {
            var options = new AuthenticationProperties
            {
                AllowRefresh = true,
                IsPersistent = true,
                ExpiresUtc = token.RefreshTokenExpiration ?? DateTime.UtcNow.AddDays(7)
            };

            var tokens = new List<Claim> { new("access_token", token.token) };
            if (!string.IsNullOrWhiteSpace(token.RefreshToken))
                tokens.Add(new Claim("refresh_token", token.RefreshToken));
            if (token.RefreshTokenExpiration.HasValue)
                tokens.Add(new Claim("refresh_token_expiration", token.RefreshTokenExpiration.Value.ToString("o")));

            await HttpContext.SignInAsync(SsoSignIn.CreatePrincipal(token, HttpContext.Request, tokens), options);

            if (!string.IsNullOrEmpty(ReturnUrl))
                return RedirectToLocal(ReturnUrl);
            return RedirectToLocal(StartPage(token.roles));
        }

        private ActionResult RedirectToLocal(string returnUrl)
        {
            if (Url.IsLocalUrl(returnUrl))
            {
                return Redirect(returnUrl);
            }
            return RedirectToAction("index", "home");
        }

        [HttpPost("logout")]
        [ValidateAntiForgeryToken]
        public async Task<ActionResult> LogOut()
        {
            // Signed in with Sikkim GO: end the session here and there (with the id token), then back to the login page
            // (a session without the API's token can only have come from Sikkim GO too)
            if (_sso.IsConfigured && (SsoSignIn.IsSsoSession(User) || User.FindFirst("access_token") == null))
                return SignOut(new AuthenticationProperties { RedirectUri = Url.Action(nameof(Login), new { signedOut = true }) },
                    CookieAuthenticationDefaults.AuthenticationScheme, SsoSignIn.Scheme);

            var refreshToken = User.Claims.FirstOrDefault(c => c.Type == "refresh_token")?.Value;
            if (!string.IsNullOrWhiteSpace(refreshToken))
            {
                try
                {
                    await _httpService.PostAsync<ApiResponseDto<string>>("api/account/logout", new RevokeTokenRequestDto
                    {
                        RefreshToken = refreshToken
                    });
                }
                catch
                {
                    // Ensure local sign-out still proceeds if API call encounters network error
                }
            }
            await HttpContext.SignOutAsync();
            return RedirectToAction(nameof(Login), new { signedOut = true });
        }

        [AllowAnonymous]
        public ActionResult Register()
        {
            return View();
        }

        [HttpPost]
        [AllowAnonymous]
        [ValidateAntiForgeryToken]
        public async Task<ActionResult> Register(RegisterDto model, string? returnUrl = null)
        {
            if (!ModelState.IsValid)
            {
                return View(model);
            }

            var result = await _httpService.PostAsync<ApiResponseDto<string>>($"api/account/register", model);
            if (result!.Success)
            {
                TempData["Type"] = "success";
                TempData["Message"] = "User registered";
                return RedirectToAction("register", "account", new { Area = "" });
            }

            ModelState.AddModelError("", result.Message!);
            return View(model);
        }

        [HttpGet("change-password")]
        public IActionResult ChangePassword()
        {
            return PartialView("_PasswordUpdateModal", new ChangePasswordDto());
        }

        [HttpPost("change-password")]
        public async Task<IActionResult> ChangePassword(ChangePasswordDto model)
        {
            if (ModelState.IsValid)
            {
                var result = await _httpService.PostAsync<ApiResponseDto<string>>($"api/account/changepassword", model);
                if (result is not null && result.Success)
                {
                    return Json(new { success = true });
                }
                else
                {
                    ModelState.AddModelError(string.Empty, result!.Message ?? "Failed to update password");
                }
            }
            return PartialView("_PasswordUpdateModal", model);
        }

        [HttpPost("forgotpassword")]
        [AllowAnonymous]
        public async Task<IActionResult> ForgotPassword([FromBody] ForgotPasswordRequest request)
        {
            if (!ModelState.IsValid)
                return BadRequest(new { success = false, message = "Invalid email address" });

            if (string.IsNullOrEmpty(request.Email))
                return BadRequest(new { success = false, message = "Email is required" });

            try
            {
                var result = await _httpService.PostAsync<ApiResponseDto<string>>($"api/account/forgotpassword", request);

                if (result?.Success == true)
                {
                    return Ok(new { success = true, message = result.Data });
                }
                else
                {
                    return BadRequest(new { success = false, message = result?.Message ?? "Unable to process your request. Please try again." });
                }
            }
            catch (Exception ex)
            {
                return StatusCode(500, new { success = false, message = "An error occurred while processing your request." });
            }
        }

        [HttpGet("reset-password")]
        [AllowAnonymous]
        public IActionResult ResetPassword(string token, string email)
        {
            // Validate that token and email are provided
            if (string.IsNullOrEmpty(token) || string.IsNullOrEmpty(email))
            {
                // Redirect to login with error message
                TempData["Type"] = "error";
                TempData["Message"] = "Invalid reset link. Please request a new password reset.";
                return RedirectToAction("login", "account");
            }

            // Create and populate the DTO with token and email
            var model = new ResetPasswordRequest
            {
                Token = token,
                Email = email
            };

            return View(model);
        }

        [HttpPost("reset-password")]
        [AllowAnonymous]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> ResetPassword(ResetPasswordRequest model)
        {
            // Validate model
            if (!ModelState.IsValid)
            {
                return View(model);
            }

            try
            {
                // Call API to reset password
                var result = await _httpService.PostAsync<ApiResponseDto<string>>("api/account/resetpassword", model);

                if (result?.Success == true)
                {
                    TempData["Type"] = "success";
                    TempData["Message"] = "Password has been reset successfully. You can now login with your new password.";
                    return RedirectToAction("login", "account");
                }
                else
                {
                    ModelState.AddModelError("", result?.Message ?? "Failed to reset password. Please try again.");
                    return View(model);
                }
            }
            catch (Exception ex)
            {
                ModelState.AddModelError("", "An error occurred while resetting your password. Please try again.");
                return View(model);
            }
        }
    }
}
