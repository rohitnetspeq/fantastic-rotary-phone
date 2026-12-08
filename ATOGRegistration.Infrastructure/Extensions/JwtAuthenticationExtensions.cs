using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;
using ATOGRegistration.Application.Interfaces.Permission;
using ATOGRegistration.Infrastructure.Data;
using ATOGRegistration.Infrastructure.Services;
using ATOGRegistration.Workflow.Data;
using System.Security.Claims;
using System.Text;

namespace ATOGRegistration.Infrastructure.Extensions;

public static class JwtAuthenticationExtensions
{
    /// <summary>Picks the scheme of the request's token: Sikkim GO's access tokens go to "Sso", the API's own to "Bearer".</summary>
    private const string SelectorScheme = "BearerOrSso";

    public static IServiceCollection AddJwtAuthentication(this IServiceCollection services, IConfiguration configuration)
    {
        var sso = configuration.GetSection(SsoOptions.Section).Get<SsoOptions>() ?? new SsoOptions();
        var defaultScheme = sso.IsConfigured ? SelectorScheme : JwtBearerDefaults.AuthenticationScheme;

        var builder = services.AddAuthentication(options =>
        {
            options.DefaultAuthenticateScheme = defaultScheme;
            options.DefaultChallengeScheme = defaultScheme;
            options.DefaultScheme = defaultScheme;
        })
        .AddJwtBearer(options =>
        {
            options.TokenValidationParameters = new TokenValidationParameters
            {
                ValidateIssuer = true,
                ValidateAudience = true,
                ValidateLifetime = true,
                ValidateIssuerSigningKey = true,
                ValidIssuer = configuration["TokenAuthentication:Issuer"],
                ValidAudience = configuration["TokenAuthentication:Audience"],
                IssuerSigningKey = new SymmetricSecurityKey(
                    Encoding.UTF8.GetBytes(configuration["TokenAuthentication:SecretKey"]!)),
                ClockSkew = TimeSpan.FromSeconds(30),
            };
        });

        if (sso.IsConfigured)
            builder.AddSsoBearer(sso);

        return services;
    }

    /// <summary>
    /// Sikkim GO's access tokens (signature and issuer from its discovery document). Only tokens issued to the configured
    /// clients are accepted; the user id is the sub and the roles are this application's (synced directory and Identity),
    /// never the token's, which hold the person's roles of every application. A person blocked in Sikkim GO is refused.
    /// </summary>
    private static void AddSsoBearer(this AuthenticationBuilder builder, SsoOptions sso)
    {
        var issuer = sso.Authority.TrimEnd('/');
        var reader = new JsonWebTokenHandler();

        builder.AddPolicyScheme(SelectorScheme, "API token or Sikkim GO token", options =>
        {
            options.ForwardDefaultSelector = context =>
            {
                var header = context.Request.Headers.Authorization.ToString();
                if (header.StartsWith("Bearer ", StringComparison.OrdinalIgnoreCase))
                {
                    var token = header["Bearer ".Length..].Trim();
                    if (reader.CanReadToken(token) && string.Equals(reader.ReadJsonWebToken(token).Issuer?.TrimEnd('/'), issuer, StringComparison.OrdinalIgnoreCase))
                        return SsoOptions.Scheme;
                }
                return JwtBearerDefaults.AuthenticationScheme;
            };
        });

        builder.AddJwtBearer(SsoOptions.Scheme, options =>
        {
            options.Authority = issuer;
            options.RequireHttpsMetadata = sso.RequireHttpsMetadata;
            options.MapInboundClaims = false;
            options.TokenValidationParameters = new TokenValidationParameters
            {
                ValidateIssuer = true,
                ValidateAudience = !string.IsNullOrWhiteSpace(sso.Audience),
                ValidAudience = sso.Audience,
                ValidateLifetime = true,
                ClockSkew = TimeSpan.FromSeconds(30),
                NameClaimType = ClaimTypes.Name,
                RoleClaimType = ClaimTypes.Role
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
                    var subject = principal.FindFirst("sub")?.Value;
                    if (string.IsNullOrWhiteSpace(subject))
                    {
                        Refuse(context, "the token has no sub (a service token, not a person's)");
                        return;
                    }

                    var services = context.HttpContext.RequestServices;
                    var blocked = await services.GetRequiredService<WorkflowDbContext>().utblWfUsers.AsNoTracking()
                        .AnyAsync(u => u.Id == subject && !u.IsActive, context.HttpContext.RequestAborted);
                    if (blocked)
                    {
                        Refuse(context, $"user {subject} is blocked in the single sign-on");
                        return;
                    }

                    // This application's view of the person: account id = sub, user name and roles from here
                    var userName = await services.GetRequiredService<ApplicationDbContext>().Users.AsNoTracking()
                        .Where(u => u.Id == subject).Select(u => u.UserName).FirstOrDefaultAsync(context.HttpContext.RequestAborted);
                    var roles = await services.GetRequiredService<IUserRoleProvider>().GetRolesAsync(subject);

                    var claims = new List<Claim>
                    {
                        new(ClaimTypes.NameIdentifier, subject),
                        new(ClaimTypes.Name, userName ?? subject),
                        new("sub", subject),
                        new("client_id", clientId)
                    };
                    claims.AddRange(roles.Distinct(StringComparer.OrdinalIgnoreCase).Select(r => new Claim(ClaimTypes.Role, r)));
                    context.Principal = new ClaimsPrincipal(new ClaimsIdentity(claims, SsoOptions.Scheme, ClaimTypes.Name, ClaimTypes.Role));
                }
            };
        });
    }

    private static ILogger Logger(HttpContext context) =>
        context.RequestServices.GetRequiredService<ILoggerFactory>().CreateLogger("ATOGRegistration.Sso");

    private static void Refuse(TokenValidatedContext context, string reason)
    {
        Logger(context.HttpContext).LogWarning("Sikkim GO token refused on {Path}: {Reason}", context.Request.Path, reason);
        context.Fail(reason);
    }
}
