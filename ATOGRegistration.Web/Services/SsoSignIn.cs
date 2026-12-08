using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Authentication.OpenIdConnect;
using Microsoft.AspNetCore.Mvc.ViewFeatures;
using Microsoft.Extensions.Options;
using ATOGRegistration.Application.DTOs;
using ATOGRegistration.Shared.Models;
using ATOGRegistration.Web.Utilities;
using Microsoft.IdentityModel.Tokens;
using System.Net.Http.Headers;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace ATOGRegistration.Web.Services
{
    /// <summary>
    /// Configuration section "Sso" of the Web app: the single sign-on (Sikkim GO, IdentityServer4) people sign in with
    /// (OpenID Connect, authorization code with PKCE). Sikkim GO's access token is then sent to the API, which accepts it.
    /// </summary>
    public class SsoSignInOptions
    {
        public const string Section = "Sso";

        /// <summary>The login page's button, e.g. "Sign in with Sikkim GO".</summary>
        public string Name { get; set; } = "Sign in with Sikkim GO";

        /// <summary>Sikkim GO's issuer, e.g. https://sso.sikkim.gov.in.</summary>
        public string Authority { get; set; } = string.Empty;

        /// <summary>This application's client in Sikkim GO (its roles belong to it) and the client's secret.</summary>
        public string ClientId { get; set; } = string.Empty;
        public string? ClientSecret { get; set; }

        /// <summary>
        /// Scopes asked for; the access token carries the API scopes the API requires (its Sso:RequiredScopes).
        /// offline_access gives a refresh token, so the access token is renewed without signing in again.
        /// </summary>
        public string Scopes { get; set; } = "openid profile email phone_number offline_access";

        /// <summary>"code id_token" (hybrid, the client's grant type hybrid) or "code" (grant type authorization_code).</summary>
        public string ResponseType { get; set; } = "code id_token";

        /// <summary>HTTPS for Sikkim GO's discovery document; off only for Sikkim GO on this machine (development).</summary>
        public bool RequireHttpsMetadata { get; set; } = true;

        /// <summary>The addresses here registered in Sikkim GO: redirect URI, post-logout redirect URI and front-channel logout URI.</summary>
        public string CallbackPath { get; set; } = "/signin-oidc";
        public string SignedOutCallbackPath { get; set; } = "/signout-callback-oidc";
        public string RemoteSignOutPath { get; set; } = "/signout-oidc";

        /// <summary>
        /// When Sikkim GO is the only way in (the API's Sso:PasswordSignIn is off): true sends /account/login straight to
        /// Sikkim GO; false (default) shows the login page with its "Sign in with Sikkim GO" button.
        /// </summary>
        public bool AutoRedirect { get; set; }

        public bool IsConfigured => Uri.TryCreate(Authority, UriKind.Absolute, out _) && !string.IsNullOrWhiteSpace(ClientId);
    }

    /// <summary>Sign-in with Sikkim GO for the Web app: the OpenID Connect handler, the session cookie's claims and token renewal.</summary>
    public static class SsoSignIn
    {
        public const string Scheme = OpenIdConnectDefaults.AuthenticationScheme;

        /// <summary>The cookie claim telling a Sikkim GO session from a password one.</summary>
        public const string ProviderClaim = "ext_provider";
        public const string ProviderValue = "sso";

        public const string ApiClientName = "ATOGRegistration.Web.SsoSession";
        public const string TokenClientName = "ATOGRegistration.Web.SsoToken";

        public static bool IsSsoSession(ClaimsPrincipal? user) => user?.FindFirst(ProviderClaim)?.Value == ProviderValue;

        /// <summary>Adds the OpenID Connect handler when "Sso" is set up.</summary>
        public static AuthenticationBuilder AddSsoSignIn(this AuthenticationBuilder builder, IServiceCollection services, IConfiguration configuration)
        {
            var sso = configuration.GetSection(SsoSignInOptions.Section).Get<SsoSignInOptions>() ?? new SsoSignInOptions();
            services.Configure<SsoSignInOptions>(configuration.GetSection(SsoSignInOptions.Section));
            services.AddHttpClient(ApiClientName, client => client.BaseAddress = new Uri(configuration["ApiBaseUrl"] ?? "https://localhost:7001/"));
            services.AddHttpClient(TokenClientName, client => client.Timeout = TimeSpan.FromSeconds(20));
            if (!sso.IsConfigured)
                return builder;

            return builder.AddOpenIdConnect(Scheme, options =>
            {
                options.SignInScheme = CookieAuthenticationDefaults.AuthenticationScheme;
                options.SignOutScheme = CookieAuthenticationDefaults.AuthenticationScheme;
                options.Authority = sso.Authority.TrimEnd('/');
                options.RequireHttpsMetadata = sso.RequireHttpsMetadata;
                options.ClientId = sso.ClientId;
                options.ClientSecret = sso.ClientSecret;
                // Hybrid ("code id_token", answered by form post), as the other Sikkim GO clients: the client's grant type
                // is hybrid (IdentityServer4 refuses a client with both hybrid and authorization_code)
                options.ResponseType = sso.ResponseType;
                options.ResponseMode = sso.ResponseType.Contains("id_token") ? "form_post" : "query";
                options.UsePkce = true;   // used with "code" only
                options.Scope.Clear();
                foreach (var scope in sso.Scopes.Split(' ', StringSplitOptions.RemoveEmptyEntries))
                    options.Scope.Add(scope);
                options.CallbackPath = sso.CallbackPath;
                options.SignedOutCallbackPath = sso.SignedOutCallbackPath;
                options.RemoteSignOutPath = sso.RemoteSignOutPath;
                options.MapInboundClaims = false;
                options.GetClaimsFromUserInfoEndpoint = false;   // the API reads them when the session starts
                // The tokens reach OnTicketReceived through the properties; the session moves them into its claims
                options.SaveTokens = true;

                options.Events = new OpenIdConnectEvents
                {
                    OnRedirectToIdentityProvider = context =>
                    {
                        // The handler adds PKCE for "code" only; Sikkim GO clients may require it for hybrid too. The verifier
                        // goes where the handler looks when it redeems the code ("code_verifier" in the state's properties).
                        if (string.IsNullOrEmpty(context.ProtocolMessage.GetParameter("code_challenge")))
                        {
                            var verifier = Base64UrlEncoder.Encode(RandomNumberGenerator.GetBytes(32));
                            context.Properties.Items["code_verifier"] = verifier;
                            context.ProtocolMessage.SetParameter("code_challenge", Base64UrlEncoder.Encode(SHA256.HashData(Encoding.ASCII.GetBytes(verifier))));
                            context.ProtocolMessage.SetParameter("code_challenge_method", "S256");
                        }
                        return Task.CompletedTask;
                    },
                    OnTicketReceived = StartSessionAsync,
                    OnRedirectToIdentityProviderForSignOut = context =>
                    {
                        // Sikkim GO sends the browser back to the post-logout address only with the id token
                        var idToken = context.HttpContext.User.FindFirst("id_token")?.Value;
                        if (!string.IsNullOrEmpty(idToken))
                            context.ProtocolMessage.IdTokenHint = idToken;
                        return Task.CompletedTask;
                    },
                    OnRemoteFailure = context =>
                    {
                        Fail(context.HttpContext, context.Failure?.Message);
                        context.Response.Redirect("/Account/Login");
                        context.HandleResponse();
                        return Task.CompletedTask;
                    },
                    OnAccessDenied = context =>
                    {
                        Fail(context.HttpContext, "The sign-in was cancelled.");
                        context.Response.Redirect("/Account/Login");
                        context.HandleResponse();
                        return Task.CompletedTask;
                    }
                };
            });
        }

        /// <summary>
        /// Sikkim GO signed the person in and the code was redeemed: the API starts their session with the access token
        /// (directory refresh, account, roles here), and the cookie keeps Sikkim GO's tokens for calls to the API, renewal
        /// and signing out. Runs at the very end (hybrid raises TokenValidated only once, before the code is redeemed).
        /// </summary>
        private static async Task StartSessionAsync(TicketReceivedContext context)
        {
            var properties = context.Properties!;
            var accessToken = properties.GetTokenValue("access_token");
            var refreshToken = properties.GetTokenValue("refresh_token");
            var idToken = properties.GetTokenValue("id_token");
            if (string.IsNullOrEmpty(accessToken))
            {
                Refuse(context, "The sign-in gave no access token.");
                return;
            }

            ApiResponseDto<TokenDto>? session = null;
            try
            {
                var client = context.HttpContext.RequestServices.GetRequiredService<IHttpClientFactory>().CreateClient(ApiClientName);
                using var request = new HttpRequestMessage(HttpMethod.Post, "api/account/sso-session");
                request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);
                using var response = await client.SendAsync(request, context.HttpContext.RequestAborted);
                var body = await response.Content.ReadAsStringAsync(context.HttpContext.RequestAborted);
                if (!string.IsNullOrWhiteSpace(body))
                    session = JsonSerializer.Deserialize<ApiResponseDto<TokenDto>>(body, new JsonSerializerOptions { PropertyNameCaseInsensitive = true });
                if (session == null && !response.IsSuccessStatusCode)
                    session = ApiResponseDto<TokenDto>.Error(response.StatusCode == System.Net.HttpStatusCode.Unauthorized
                        ? "This application does not accept the sign-in (the API refused Sikkim GO's token; see the API's log)." : "The sign-in could not be completed.");
            }
            catch (Exception ex) when (ex is HttpRequestException or JsonException or TaskCanceledException)
            {
                session = ApiResponseDto<TokenDto>.Error("The application cannot be reached now. Try again.");
            }

            if (session is not { Success: true } || session.Data == null)
            {
                Refuse(context, session?.Message ?? "The sign-in could not be completed.");
                return;
            }

            var extra = new List<Claim>
            {
                new(ProviderClaim, ProviderValue),
                new("access_token", accessToken)
            };
            if (!string.IsNullOrEmpty(refreshToken))
                extra.Add(new Claim("refresh_token", refreshToken));
            if (!string.IsNullOrEmpty(idToken))
                extra.Add(new Claim("id_token", idToken));
            // For Sikkim GO's front-channel logout (signs this session out when the person signs out elsewhere)
            foreach (var type in new[] { "sid", "iss" })
                if (context.Principal?.FindFirst(type)?.Value is { } value)
                    extra.Add(new Claim(type, value));

            context.Principal = CreatePrincipal(session.Data, context.HttpContext.Request, extra);
            // The tokens are in the claims now: not twice in the cookie
            properties.StoreTokens(Array.Empty<AuthenticationToken>());
            // A browser session: closing the browser ends it; Sikkim GO's own session signs the person straight back in
            properties.IsPersistent = false;
            properties.AllowRefresh = true;
        }

        /// <summary>No session: back to the login page with the reason (a failed ticket would otherwise still be signed in).</summary>
        private static void Refuse(TicketReceivedContext context, string message)
        {
            context.HttpContext.RequestServices.GetRequiredService<ILoggerFactory>().CreateLogger("ATOGRegistration.Sso")
                .LogWarning("Starting the session failed: {Message}", message);
            Fail(context.HttpContext, message);
            context.Response.Redirect("/Account/Login");
            context.HandleResponse();
        }

        /// <summary>The session cookie's claims, the same for a password login and a Sikkim GO one (plus the tokens given).</summary>
        public static ClaimsPrincipal CreatePrincipal(TokenDto data, HttpRequest request, IEnumerable<Claim> extra)
        {
            var claims = new List<Claim>
            {
                new(ClaimTypes.Name, data.username),
                new(ClaimTypes.NameIdentifier, data.userid),
                new("profile_name", string.IsNullOrWhiteSpace(data.profileName) ? data.username : data.profileName),
                new("role", data.roles.FirstOrDefault() ?? string.Empty),
                new("email", data.email ?? string.Empty)
            };
            claims.AddRange(extra);
            claims.AddRange(data.roles.Select(r => new Claim(ClaimTypes.Role, r)));
            // Tie this login session to the current browser, so the cookie can't be reused from a different one.
            claims.Add(new Claim("DeviceFingerprint", ClientFingerprint.Generate(request)));
            return new ClaimsPrincipal(new ClaimsIdentity(claims, "login"));
        }

        /// <summary>New tokens from Sikkim GO with the session's refresh token; null when it refuses (the person signs in again).</summary>
        public static async Task<(string AccessToken, string? RefreshToken)?> RefreshAsync(HttpContext context, string refreshToken, CancellationToken cancellationToken)
        {
            var sso = context.RequestServices.GetRequiredService<IOptions<SsoSignInOptions>>().Value;
            var oidc = context.RequestServices.GetRequiredService<IOptionsMonitor<OpenIdConnectOptions>>().Get(Scheme);
            if (!sso.IsConfigured || oidc.ConfigurationManager == null)
                return null;

            var configuration = await oidc.ConfigurationManager.GetConfigurationAsync(cancellationToken);
            var fields = new Dictionary<string, string>
            {
                ["grant_type"] = "refresh_token",
                ["refresh_token"] = refreshToken,
                ["client_id"] = sso.ClientId
            };
            if (!string.IsNullOrEmpty(sso.ClientSecret))
                fields["client_secret"] = sso.ClientSecret;

            var client = context.RequestServices.GetRequiredService<IHttpClientFactory>().CreateClient(TokenClientName);
            using var response = await client.PostAsync(configuration.TokenEndpoint, new FormUrlEncodedContent(fields), cancellationToken);
            if (!response.IsSuccessStatusCode)
                return null;

            using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync(cancellationToken));
            if (!json.RootElement.TryGetProperty("access_token", out var access) || access.GetString() is not { Length: > 0 } accessToken)
                return null;
            // Sikkim GO issues a new refresh token each time (one-time use); keep the old one if it does not
            var newRefresh = json.RootElement.TryGetProperty("refresh_token", out var refresh) ? refresh.GetString() : null;
            return (accessToken, string.IsNullOrEmpty(newRefresh) ? refreshToken : newRefresh);
        }

        private static void Fail(HttpContext context, string? message)
        {
            var tempData = context.RequestServices.GetRequiredService<ITempDataDictionaryFactory>().GetTempData(context);
            tempData["Error"] = string.IsNullOrWhiteSpace(message) ? "The sign-in could not be completed. Try again." : message;
            tempData.Save();
        }
    }
}
