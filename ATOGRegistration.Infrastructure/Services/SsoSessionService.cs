using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using ATOGRegistration.Application.DTOs;
using ATOGRegistration.Application.Interfaces;
using ATOGRegistration.Shared.Models;
using ATOGRegistration.Workflow.Data;
using ATOGRegistration.Workflow.Interfaces;
using ATOGRegistration.Workflow.Models.Dtos.Directory;
using System.Net.Http.Headers;
using System.Security.Claims;
using System.Text.Json;

namespace ATOGRegistration.Infrastructure.Services
{
    /// <summary>
    /// Configuration section "Sso" of the API: the single sign-on (Sikkim GO, IdentityServer4) whose access tokens the API
    /// accepts. The Web app signs people in there with its own "Sso" section (OpenID Connect) and sends the access token.
    /// </summary>
    public class SsoOptions
    {
        public const string Section = "Sso";

        /// <summary>The authentication scheme of Sikkim GO's access tokens (the API's own JWT stays "Bearer").</summary>
        public const string Scheme = "Sso";

        /// <summary>The provider code of the accounts' logins (AspNetUserLogins).</summary>
        public const string LoginProvider = "sso";

        /// <summary>The name in messages, e.g. "Sikkim GO".</summary>
        public string Name { get; set; } = "Sikkim GO";

        /// <summary>Sikkim GO's issuer, e.g. https://sso.sikkim.gov.in (its signing keys come from its discovery document).</summary>
        public string Authority { get; set; } = string.Empty;

        /// <summary>HTTPS for the discovery document; off only for Sikkim GO on this machine (development).</summary>
        public bool RequireHttpsMetadata { get; set; } = true;

        /// <summary>
        /// Access tokens are accepted only when issued to one of these clients (client_id), e.g. the Web app's. Sikkim GO
        /// serves many applications: a token another application got is refused.
        /// </summary>
        public List<string> ClientIds { get; set; } = new();

        /// <summary>
        /// The token must carry at least one of these scopes (as RequiredScopes of IdentityServer's bearer token
        /// authentication), e.g. "sharedaccessapi". Empty = not checked.
        /// </summary>
        public List<string> RequiredScopes { get; set; } = new();

        /// <summary>Optional: an API resource of Sikkim GO the tokens must be for (aud); empty = not checked.</summary>
        public string? Audience { get; set; }

        /// <summary>
        /// Username/password sign-in and its pages (forgot, reset and change password, Add official). Off when every
        /// account comes from Sikkim GO; it stays on while Sikkim GO is not set up, so a misconfiguration never locks everyone out.
        /// </summary>
        public bool PasswordSignIn { get; set; } = true;

        /// <summary>
        /// A person without a role of this application gets an account (with <see cref="NewUserRole"/> when one is set).
        /// Citizens normally take their role from Sikkim GO's claims (<see cref="ClaimRoles"/>), so no new-user role is needed.
        /// </summary>
        public bool CreateUsers { get; set; } = true;
        public string? NewUserRole { get; set; }

        /// <summary>
        /// Roles taken from Sikkim GO's role claims at each sign-in (added when present, removed when gone), e.g. "Citizen".
        /// Only these names: Sikkim GO's claims list the person's roles of every application, so the rest are ignored.
        /// </summary>
        public List<string> ClaimRoles { get; set; } = new();

        /// <summary>
        /// Sikkim GO is the server the workflow directory syncs from ("Workflow:Directory:Sso"): each sign-in refreshes the
        /// person's roles from its directory API, a person blocked there is refused, and staff get an account.
        /// </summary>
        public bool SyncDirectory { get; set; } = true;

        /// <summary>New accounts take Sikkim GO's sub as their id (the directory is keyed by sub).</summary>
        public bool SubjectAsUserId { get; set; } = true;

        /// <summary>Set up with at least one check that ties tokens to this application: client ids or required scopes.</summary>
        public bool IsConfigured =>
            Uri.TryCreate(Authority, UriKind.Absolute, out _)
            && (ClientIds.Any(c => !string.IsNullOrWhiteSpace(c)) || RequiredScopes.Any(s => !string.IsNullOrWhiteSpace(s)));
    }

    public class SsoSessionService : ISsoSessionService
    {
        public const string HttpClientName = "ATOGRegistration.Sso";

        private readonly SsoOptions _options;
        private readonly IOptionsMonitor<JwtBearerOptions> _bearer;
        private readonly IHttpClientFactory _http;
        private readonly IAccountService _accounts;
        private readonly IServiceProvider _services;
        private readonly WorkflowDbContext _workflowDb;
        private readonly ILogger<SsoSessionService> _logger;

        public SsoSessionService(IOptions<SsoOptions> options, IOptionsMonitor<JwtBearerOptions> bearer, IHttpClientFactory http, IAccountService accounts,
            IServiceProvider services, WorkflowDbContext workflowDb, ILogger<SsoSessionService> logger)
        {
            _options = options.Value;
            _bearer = bearer;
            _http = http;
            _accounts = accounts;
            _services = services;
            _workflowDb = workflowDb;
            _logger = logger;
        }

        public bool IsConfigured => _options.IsConfigured;

        public bool PasswordSignIn => _options.PasswordSignIn || !_options.IsConfigured;

        public string ProviderName => string.IsNullOrWhiteSpace(_options.Name) ? "the single sign-on" : _options.Name;

        public async Task<Result<TokenDto>> StartSessionAsync(ClaimsPrincipal token, string accessToken, CancellationToken cancellationToken = default)
        {
            var subject = token.FindFirst("sub")?.Value;
            if (string.IsNullOrWhiteSpace(subject))
                return Result<TokenDto>.Fail("The sign-in gave no identity.");

            // Name, e-mail, mobile and roles from Sikkim GO's user info (its access tokens carry only the sub)
            var (info, claimedRoles) = await UserInfoAsync(accessToken, cancellationToken);
            string? Info(string claim) => info.TryGetValue(claim, out var value) && !string.IsNullOrWhiteSpace(value) ? value : null;
            var claimRoles = _options.ClaimRoles.Where(r => !string.IsNullOrWhiteSpace(r)).Select(r => r.Trim()).ToList();

            var directoryUser = false;
            if (_options.SyncDirectory)
            {
                var standing = await RefreshFromDirectoryAsync(subject, Info("name"), Info("email"), Info("phone_number"), cancellationToken);
                if (standing == DirectoryStanding.Blocked)
                    return Result<TokenDto>.Fail($"Your {ProviderName} account is blocked. Ask the help desk.");
                directoryUser = standing == DirectoryStanding.Staff;
            }

            return await _accounts.ExternalSessionAsync(new ExternalIdentityDto
            {
                Provider = SsoOptions.LoginProvider,
                ProviderName = ProviderName,
                Subject = subject,
                Name = Info("name"),
                Email = Info("email"),
                Phone = Info("phone_number"),
                CreateUser = _options.CreateUsers,
                NewUserRole = _options.NewUserRole,
                DirectoryUser = directoryUser,
                ClaimRoles = claimRoles,
                GrantedClaimRoles = claimRoles.Where(r => claimedRoles?.Contains(r, StringComparer.OrdinalIgnoreCase) == true).ToList(),
                ClaimRolesKnown = claimedRoles != null,
                SubjectAsUserId = _options.SubjectAsUserId
            }, cancellationToken);
        }

        /// <summary>
        /// Sikkim GO's user info endpoint (from its discovery document) with the person's access token: its text claims and
        /// its role claims (a string or an array). Roles are null when it cannot answer, so roles here are then left as they are.
        /// </summary>
        private async Task<(Dictionary<string, string> Values, List<string>? Roles)> UserInfoAsync(string accessToken, CancellationToken cancellationToken)
        {
            var values = new Dictionary<string, string>(StringComparer.Ordinal);
            List<string>? roles = null;
            try
            {
                var manager = _bearer.Get(SsoOptions.Scheme).ConfigurationManager;
                if (manager == null)
                    return (values, roles);
                var configuration = await manager.GetConfigurationAsync(cancellationToken);
                if (string.IsNullOrWhiteSpace(configuration.UserInfoEndpoint))
                    return (values, roles);

                using var request = new HttpRequestMessage(HttpMethod.Get, configuration.UserInfoEndpoint);
                request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);
                using var response = await _http.CreateClient(HttpClientName).SendAsync(request, cancellationToken);
                if (!response.IsSuccessStatusCode)
                {
                    _logger.LogWarning("{Provider} user info answered {Status}", ProviderName, (int)response.StatusCode);
                    return (values, roles);
                }

                using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync(cancellationToken));
                foreach (var property in json.RootElement.EnumerateObject().Where(p => p.Value.ValueKind == JsonValueKind.String))
                    values[property.Name] = property.Value.GetString()!;
                roles = new List<string>();
                if (json.RootElement.TryGetProperty("role", out var role))
                {
                    if (role.ValueKind == JsonValueKind.String)
                        roles.Add(role.GetString()!);
                    else if (role.ValueKind == JsonValueKind.Array)
                        roles.AddRange(role.EnumerateArray().Where(r => r.ValueKind == JsonValueKind.String).Select(r => r.GetString()!));
                }
            }
            catch (Exception ex) when (ex is HttpRequestException or JsonException or InvalidOperationException or TaskCanceledException && !cancellationToken.IsCancellationRequested)
            {
                _logger.LogWarning(ex, "{Provider} user info could not be read", ProviderName);
            }
            return (values, roles);
        }

        private enum DirectoryStanding { None, Staff, Blocked }

        /// <summary>
        /// Refreshes the person from Sikkim GO's directory (one call), then reads what the workflow directory holds for
        /// them: staff (a role of this application), blocked there, or neither (e.g. a citizen). When Sikkim GO cannot be
        /// reached the last synced copy decides. Only staff are recorded as signed in, so citizens do not fill the directory.
        /// </summary>
        private async Task<DirectoryStanding> RefreshFromDirectoryAsync(string subject, string? name, string? email, string? phone, CancellationToken cancellationToken)
        {
            if (_services.GetService(typeof(IWorkflowDirectorySync)) is not IWorkflowDirectorySync { IsConfigured: true } sync)
            {
                _logger.LogWarning("Sso:SyncDirectory is on but Workflow:Directory is not Local with an Sso section");
                return DirectoryStanding.None;
            }

            var refreshed = await sync.SyncUserAsync(subject, cancellationToken);
            if (!refreshed.Success)
                _logger.LogWarning("Refreshing {Subject} from the sign-on directory failed: {Message}; using the last synced copy", subject, refreshed.Message);

            var user = await _workflowDb.utblWfUsers.AsNoTracking()
                .Where(u => u.Id == subject)
                .Select(u => new { u.IsActive, HasRole = u.Roles.Any(r => r.Role.IsActive) })
                .FirstOrDefaultAsync(cancellationToken);
            if (user == null || !user.HasRole)
                return DirectoryStanding.None;
            if (!user.IsActive)
                return DirectoryStanding.Blocked;

            await sync.SignInAsync(new DirectorySignIn { UserId = subject, DisplayName = name, Email = email, Mobile = phone }, cancellationToken);
            return DirectoryStanding.Staff;
        }
    }
}
