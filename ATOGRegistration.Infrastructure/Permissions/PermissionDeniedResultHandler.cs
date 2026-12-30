using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Authorization.Policy;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using ATOGRegistration.Infrastructure.Data;
using ATOGRegistration.Shared.Models;
using System.Text.Json;

namespace ATOGRegistration.Infrastructure.Permissions
{
    /// <summary>
    /// A refused API call answers JSON that says why, instead of an empty 401/403: which permission is missing (its
    /// display name from the permission catalogue and its key), so the page that made the call can show it.
    /// </summary>
    public class PermissionDeniedResultHandler : IAuthorizationMiddlewareResultHandler
    {
        private static readonly JsonSerializerOptions SerializerOptions = new(JsonSerializerDefaults.Web);
        private readonly AuthorizationMiddlewareResultHandler _default = new();

        public async Task HandleAsync(RequestDelegate next, HttpContext context, AuthorizationPolicy policy, PolicyAuthorizationResult authorizeResult)
        {
            if (authorizeResult.Succeeded || context.Response.HasStarted)
            {
                await _default.HandleAsync(next, context, policy, authorizeResult);
                return;
            }

            // Not signed in (or the token expired): the challenge stays as it is, so the caller can refresh the token
            if (authorizeResult.Challenged)
            {
                await _default.HandleAsync(next, context, policy, authorizeResult);
                return;
            }

            var keys = authorizeResult.AuthorizationFailure?.FailedRequirements.OfType<PermissionRequirement>()
                .Select(r => r.Permission).Distinct().ToList() ?? new List<string>();
            var message = keys.Count == 0
                ? "You do not have access to do this."
                : $"You do not have the permission {await DescribeAsync(context, keys)} needed to do this. Ask your administrator to grant it to you or to your role.";

            context.Response.StatusCode = StatusCodes.Status403Forbidden;
            context.Response.ContentType = "application/json";
            await context.Response.WriteAsync(JsonSerializer.Serialize(ApiResponseDto<object>.Error(message), SerializerOptions));
        }

        /// <summary>"View Applications" (Applications.Read), from the permission catalogue; the key alone when it has no entry.</summary>
        private static async Task<string> DescribeAsync(HttpContext context, IReadOnlyList<string> keys)
        {
            Dictionary<string, string> names;
            try
            {
                var db = context.RequestServices.GetRequiredService<ApplicationDbContext>();
                names = (await db.utblAppPermissionCatalogs.AsNoTracking()
                        .Where(c => keys.Contains(c.PermissionKey))
                        .Select(c => new { c.PermissionKey, c.DisplayName })
                        .ToListAsync(context.RequestAborted))
                    .Where(c => !string.IsNullOrWhiteSpace(c.DisplayName))
                    .GroupBy(c => c.PermissionKey, StringComparer.OrdinalIgnoreCase)
                    .ToDictionary(g => g.Key, g => g.First().DisplayName!, StringComparer.OrdinalIgnoreCase);
            }
            catch (Exception)
            {
                names = new Dictionary<string, string>();
            }

            return string.Join(", ", keys.Select(k => names.TryGetValue(k, out var name) && !string.Equals(name, k, StringComparison.OrdinalIgnoreCase)
                ? $"\"{name}\" ({k})"
                : $"\"{k}\""));
        }
    }
}
