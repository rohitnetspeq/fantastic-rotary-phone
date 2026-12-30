using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.Extensions.Options;
using ATOGRegistration.Shared.Models;
using System.Security.Cryptography;
using System.Text;

namespace ATOGRegistration.Api.Integration
{
    /// <summary>
    /// Configuration section "Integrations": keys the services' own code (callbacks, background jobs, other systems)
    /// uses to call api/integration/* server to server. Keys are never in appsettings.json: give them by environment
    /// variable (Integrations__Keys__0__Key) or user secrets; each key at least 32 characters.
    /// </summary>
    public class IntegrationOptions
    {
        public const string Section = "Integrations";
        public List<IntegrationKeyOptions> Keys { get; set; } = new();
    }

    public class IntegrationKeyOptions
    {
        /// <summary>Who uses it, recorded as the actor (e.g. "lsrs").</summary>
        public string Name { get; set; } = string.Empty;
        public string? Key { get; set; }

        /// <summary>What it may do: "payments" (record payments), "workflow" (start, events, actions on behalf of an officer).</summary>
        public List<string> Scopes { get; set; } = new();
    }

    /// <summary>
    /// Lets the request through only with a configured key (header X-Integration-Key) that has the scope; the key's
    /// name is kept in HttpContext.Items["integration"]. Used on [AllowAnonymous] integration endpoints.
    /// </summary>
    [AttributeUsage(AttributeTargets.Class | AttributeTargets.Method)]
    public class IntegrationKeyAttribute : Attribute, IAsyncAuthorizationFilter
    {
        public const string Header = "X-Integration-Key";
        public const string ItemName = "integration";
        private const int MinimumKeyLength = 32;

        public IntegrationKeyAttribute(string scope)
        {
            Scope = scope;
        }

        public string Scope { get; }

        public Task OnAuthorizationAsync(AuthorizationFilterContext context)
        {
            var options = context.HttpContext.RequestServices.GetRequiredService<IOptionsSnapshot<IntegrationOptions>>().Value;
            var sent = context.HttpContext.Request.Headers[Header].ToString();
            var match = string.IsNullOrEmpty(sent) ? null : options.Keys.FirstOrDefault(k =>
                k.Key is { Length: >= MinimumKeyLength } key && CryptographicOperations.FixedTimeEquals(Encoding.UTF8.GetBytes(key), Encoding.UTF8.GetBytes(sent)));

            if (match == null)
                context.Result = new UnauthorizedObjectResult(ApiResponseDto<string>.Error("A valid integration key is required."));
            else if (!match.Scopes.Contains(Scope, StringComparer.OrdinalIgnoreCase))
                context.Result = new ObjectResult(ApiResponseDto<string>.Error($"This integration key may not use {Scope}.")) { StatusCode = StatusCodes.Status403Forbidden };
            else
                context.HttpContext.Items[ItemName] = string.IsNullOrWhiteSpace(match.Name) ? "integration" : match.Name.Trim();
            return Task.CompletedTask;
        }
    }
}
