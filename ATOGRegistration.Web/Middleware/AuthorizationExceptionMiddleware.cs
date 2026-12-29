using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Mvc.ViewFeatures;

namespace ATOGRegistration.Web.Middleware
{
    public class UnauthorizedApiException : Exception
    {
        public UnauthorizedApiException(string message, bool sessionEnded = false) : base(message)
        {
            SessionEnded = sessionEnded;
        }

        /// <summary>The API refused the session itself (401 even after renewing the token), not just this page (403).</summary>
        public bool SessionEnded { get; }
    }
    public class AuthorizationExceptionMiddleware
    {
        private const string AccessDeniedPath = "/Home/AccessDenied";

        private readonly RequestDelegate _next;
        private readonly ILogger<AuthorizationExceptionMiddleware> _logger;

        public AuthorizationExceptionMiddleware(RequestDelegate next, ILogger<AuthorizationExceptionMiddleware> logger)
        {
            _next = next;
            _logger = logger;
        }

        public async Task Invoke(HttpContext context)
        {
            try
            {
                await _next(context);
            }
            catch (UnauthorizedApiException ex)
            {
                if (context.Response.HasStarted)
                    return;

                _logger.LogWarning("The API refused {Path} for {User}: {Message}", context.Request.Path, context.User.Identity?.Name, ex.Message);

                // A script's call (buttons, dropdowns) gets the reason as JSON it can show; a page goes to Access Denied
                if (IsAjax(context.Request))
                {
                    context.Response.StatusCode = ex.SessionEnded ? StatusCodes.Status401Unauthorized : StatusCodes.Status403Forbidden;
                    await context.Response.WriteAsJsonAsync(new { success = false, message = ex.Message });
                    return;
                }

                // The session is over: sign out here and sign in again (Access Denied would call the API again and loop)
                if (ex.SessionEnded)
                {
                    await context.SignOutAsync();
                    var tempData = context.RequestServices.GetRequiredService<ITempDataDictionaryFactory>().GetTempData(context);
                    tempData["Error"] = ex.Message;
                    tempData.Save();
                    context.Response.Redirect("/Account/signin/sso");
                    return;
                }

                // Access Denied itself was refused (its layout calls the API): answer plainly instead of redirecting to itself
                if (context.Request.Path.StartsWithSegments(AccessDeniedPath, StringComparison.OrdinalIgnoreCase))
                {
                    context.Response.StatusCode = StatusCodes.Status403Forbidden;
                    context.Response.ContentType = "text/html; charset=utf-8";
                    await context.Response.WriteAsync("<!DOCTYPE html><html><body style=\"font-family:sans-serif;padding:2rem\"><h3>Access denied</h3><p>"
                        + System.Net.WebUtility.HtmlEncode(ex.Message)
                        + "</p><form method=\"get\" action=\"/Account/signin/sso\"><button type=\"submit\">Back to sign in</button></form></body></html>");
                    return;
                }

                // The API's reason (e.g. which permission is missing) is shown on Access Denied
                var deniedTempData = context.RequestServices.GetRequiredService<ITempDataDictionaryFactory>().GetTempData(context);
                deniedTempData["AccessDeniedReason"] = ex.Message;
                deniedTempData.Save();
                context.Response.Redirect(AccessDeniedPath);
            }
        }

        private static bool IsAjax(HttpRequest request) =>
            string.Equals(request.Headers["X-Requested-With"], "XMLHttpRequest", StringComparison.OrdinalIgnoreCase)
            || request.Headers.Accept.Any(a => a != null && a.Contains("application/json", StringComparison.OrdinalIgnoreCase))
            || (request.ContentType?.Contains("application/json", StringComparison.OrdinalIgnoreCase) ?? false)
            || string.Equals(request.Headers["Sec-Fetch-Dest"], "empty", StringComparison.OrdinalIgnoreCase);
    }
}
