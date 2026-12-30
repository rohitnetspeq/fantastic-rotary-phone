using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;
using ATOGRegistration.Application.Helpers;
using ATOGRegistration.Infrastructure.Services;
using ATOGRegistration.Workflow.Data;

namespace ATOGRegistration.Infrastructure.Extensions;

public static class JwtAuthenticationExtensions
{
    /// <summary>
    /// The API accepts Sikkim GO's access tokens only (scheme "Sso"): Sikkim GO is the single identity provider, so there
    /// are no API tokens, passwords or local accounts. The identity is the token's claims plus Sikkim GO's user info
    /// (<see cref="SsoPrincipal"/>); nothing is read from ASP.NET Identity tables.
    /// </summary>
    public static IServiceCollection AddJwtAuthentication(this IServiceCollection services, IConfiguration configuration)
    {
        var sso = configuration.GetSection(SsoOptions.Section).Get<SsoOptions>() ?? new SsoOptions();
        if (!sso.IsConfigured)
            throw new InvalidOperationException(
                $"The \"{SsoOptions.Section}\" section is not set up: Authority and ClientIds (or RequiredScopes) are required. Sikkim GO is the only way to sign in.");

        services.AddAuthentication(options =>
        {
            options.DefaultAuthenticateScheme = SsoOptions.Scheme;
            options.DefaultChallengeScheme = SsoOptions.Scheme;
            options.DefaultScheme = SsoOptions.Scheme;
        })
        .AddJwtBearer(SsoOptions.Scheme, options => Configure(options, sso));

        return services;
    }

    /// <summary>
    /// Sikkim GO's access tokens (signature and issuer from its discovery document). Only tokens issued to the configured
    /// clients and scopes are accepted, they must name a person (sub), and a person blocked in the synced directory is refused.
    /// </summary>
    private static void Configure(JwtBearerOptions options, SsoOptions sso)
    {
        options.Authority = sso.Authority.TrimEnd('/');
        options.RequireHttpsMetadata = sso.RequireHttpsMetadata;
        // Sikkim GO's claim names as issued (sub, name, role ...), not the WS-Federation URIs
        options.MapInboundClaims = false;
        options.TokenValidationParameters = new TokenValidationParameters
        {
            ValidateIssuer = true,
            ValidateAudience = !string.IsNullOrWhiteSpace(sso.Audience),
            ValidAudience = sso.Audience,
            ValidateLifetime = true,
            ClockSkew = TimeSpan.FromSeconds(30),
            NameClaimType = SsoClaims.Name,
            RoleClaimType = SsoClaims.Role
        };
        options.Events = new JwtBearerEvents
        {
            // Signature, issuer or lifetime refused: say why (by default the reason is only logged at Information)
            OnAuthenticationFailed = context =>
            {
                Logger(context.HttpContext).LogWarning("Sikkim GO token refused on {Path}: {Reason}", context.Request.Path, context.Exception.Message);
                return Task.CompletedTask;
            },
            OnTokenValidated = async context =>
            {
                var principal = context.Principal!;
                var clientId = principal.FindFirst("client_id")?.Value ?? string.Empty;
                var clientIds = sso.ClientIds.Where(c => !string.IsNullOrWhiteSpace(c)).ToList();
                if (clientIds.Count > 0 && !clientIds.Contains(clientId, StringComparer.Ordinal))
                {
                    Refuse(context, $"the token was issued to client '{clientId}', not one of Sso:ClientIds");
                    return;
                }
                // At least one required scope (IdentityServer4 issues one "scope" claim per scope)
                var required = sso.RequiredScopes.Where(s => !string.IsNullOrWhiteSpace(s)).Select(s => s.Trim()).ToList();
                var scopes = principal.FindAll("scope").SelectMany(c => c.Value.Split(' ', StringSplitOptions.RemoveEmptyEntries));
                if (required.Count > 0 && !scopes.Intersect(required, StringComparer.Ordinal).Any())
                {
                    Refuse(context, $"the token has none of Sso:RequiredScopes (it has: {string.Join(' ', scopes)})");
                    return;
                }
                var subject = principal.FindFirst(SsoClaims.Subject)?.Value;
                if (string.IsNullOrWhiteSpace(subject))
                {
                    Refuse(context, "the token has no sub (a service token, not a person's)");
                    return;
                }

                var services = context.HttpContext.RequestServices;
                var cancellationToken = context.HttpContext.RequestAborted;
                var blocked = await services.GetRequiredService<WorkflowDbContext>().utblWfUsers.AsNoTracking()
                    .AnyAsync(u => u.Id == subject && !u.IsActive, cancellationToken);
                if (blocked)
                {
                    Refuse(context, $"user {subject} is blocked in the single sign-on");
                    return;
                }

                // Profile and roles Sikkim GO gives through its user info (cached per token)
                var accessToken = context.SecurityToken is JsonWebToken jwt ? jwt.EncodedToken : BearerToken(context.Request);
                var userInfo = await services.GetRequiredService<SsoUserInfo>()
                    .GetAsync(accessToken, context.SecurityToken.ValidTo, cancellationToken);
                if (userInfo == null)
                    Logger(context.HttpContext).LogWarning("No user info from Sikkim GO for {Subject}: only the token's own claims and roles apply", subject);

                var acceptsRole = await services.GetRequiredService<SsoRoleFilter>().GetAsync(cancellationToken);
                context.Principal = new System.Security.Claims.ClaimsPrincipal(SsoPrincipal.Build(principal.Claims, userInfo, acceptsRole, sso.IsSuperAdminRole));
            }
        };
    }

    private static string BearerToken(HttpRequest request)
    {
        var header = request.Headers.Authorization.ToString();
        return header.StartsWith("Bearer ", StringComparison.OrdinalIgnoreCase) ? header["Bearer ".Length..].Trim() : string.Empty;
    }

    private static ILogger Logger(HttpContext context) =>
        context.RequestServices.GetRequiredService<ILoggerFactory>().CreateLogger("ATOGRegistration.Sso");

    private static void Refuse(TokenValidatedContext context, string reason)
    {
        Logger(context.HttpContext).LogWarning("Sikkim GO token refused on {Path}: {Reason}", context.Request.Path, reason);
        context.Fail(reason);
    }
}
