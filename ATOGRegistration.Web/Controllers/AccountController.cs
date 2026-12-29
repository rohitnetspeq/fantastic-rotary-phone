using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Options;
using ATOGRegistration.Application.Helpers;
using ATOGRegistration.Web.Services;

namespace ATOGRegistration.Web.Controllers
{
    /// <summary>
    /// Signing in and out with Sikkim GO, the only identity provider: there are no passwords, registrations or local
    /// accounts here. The session cookie carries Sikkim GO's claims and tokens (SsoSignIn).
    /// </summary>
    [Route("[controller]")]
    public class AccountController : Controller
    {
        private readonly SsoSignInOptions _sso;
        public AccountController(IOptions<SsoSignInOptions> sso)
        {
            _sso = sso.Value;
        }

        /// <summary>Starts a sign-in at Sikkim GO (OpenID Connect); it sends the person back to /signin-oidc.</summary>
        [HttpGet("signin/sso")]
        [AllowAnonymous]
        public IActionResult SsoSignInStart(string? formId = null)
        {
            formId = NormalizeFormId(formId);
            if (formId != null && User.Identity?.IsAuthenticated == true)
                return RedirectToAction(nameof(SignedIn), new { formId });
            if (!_sso.IsConfigured)
                return RedirectToAction(nameof(Login), new { formId });
            return Challenge(new AuthenticationProperties
            {
                RedirectUri = Url.Action(nameof(SignedIn), new { formId })
            }, SsoSignIn.Scheme);
        }

        /// <summary>Sends signed-in users with an application role to their dashboard.</summary>
        [HttpGet("signed-in")]
        [Authorize]
        public IActionResult SignedIn(string? formId = null)
        {
            // Signed in with Sikkim GO but no role in this application: Access Denied (Logout is there)
            var roles = UserRoleClaims.GetRoles(User);
            if (roles.Count == 0)
                return RedirectToAction("AccessDenied", "Home");
            formId = NormalizeFormId(formId);
            if (formId != null)
                return RedirectToAction("Submit", "Forms", new { area = "", id = formId });
            return RedirectToAction("Index", "Dashboard", new { area = "" });
        }

        [HttpGet("login")]
        [AllowAnonymous]
        public IActionResult Login(bool signedOut = false, string? formId = null)
        {
            formId = NormalizeFormId(formId);
            ViewBag.FormId = formId;
            ViewBag.SignedOut = signedOut;
            ViewBag.SsoName = _sso.IsConfigured ? _sso.Name : null;

            // Sso:AutoRedirect: straight to Sikkim GO, unless the last attempt failed and its message must show, or the
            // person just signed out (going there again would sign them straight back in). Otherwise the page shows the
            // "Sign in with Sikkim GO" button.
            if (_sso.IsConfigured && _sso.AutoRedirect && !signedOut && TempData.Peek("Error") == null)
                return RedirectToAction(nameof(SsoSignInStart), new { formId });
            return View();
        }

        private static string? NormalizeFormId(string? value) =>
            Guid.TryParse(value, out var id) && id != Guid.Empty ? id.ToString("D") : null;

        [HttpPost("logout")]
        [ValidateAntiForgeryToken]
        public async Task<ActionResult> LogOut()
        {
            // End the session here and at Sikkim GO (with the id token), then back to the login page
            if (_sso.IsConfigured && SsoSignIn.IsSsoSession(User))
                return SignOut(new AuthenticationProperties { RedirectUri = Url.Action(nameof(Login), new { signedOut = true }) },
                    CookieAuthenticationDefaults.AuthenticationScheme, SsoSignIn.Scheme);

            await HttpContext.SignOutAsync(CookieAuthenticationDefaults.AuthenticationScheme);
            return RedirectToAction(nameof(Login), new { signedOut = true });
        }
    }
}
