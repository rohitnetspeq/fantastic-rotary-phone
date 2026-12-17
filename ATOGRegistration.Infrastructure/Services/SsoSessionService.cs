using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using ATOGRegistration.Application.DTOs;
using ATOGRegistration.Application.Helpers;
using ATOGRegistration.Application.Interfaces;
using ATOGRegistration.Caching;
using ATOGRegistration.Domain.Entities;
using ATOGRegistration.Infrastructure.Data;
using ATOGRegistration.Shared.Models;
using ATOGRegistration.Workflow.Data;
using ATOGRegistration.Workflow.Interfaces;
using ATOGRegistration.Workflow.Models.Dtos.Directory;
using System.Net.Http.Headers;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace ATOGRegistration.Infrastructure.Services
{
    /// <summary>
    /// Configuration section "Sso" of the API: the single sign-on (Sikkim GO, IdentityServer4) whose access tokens the API
    /// accepts. The Web app signs people in there with its own "Sso" section (OpenID Connect) and sends the access token.
    /// Sikkim GO is the only identity provider: there are no local accounts, passwords or API tokens.
    /// </summary>
    public class SsoOptions
    {
        public const string Section = "Sso";

        /// <summary>The authentication scheme of Sikkim GO's access tokens (the API's only scheme).</summary>
        public const string Scheme = "Sso";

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
        /// Sikkim GO's role claims list the person's roles of every application it serves. When any of
        /// <see cref="ClaimRoles"/>, <see cref="RolePrefixes"/> or <see cref="DirectoryRoles"/> is set, only roles they
        /// accept (and <see cref="SuperAdminRoles"/>) are kept; none set = every role Sikkim GO issues is kept.
        /// ClaimRoles: the public roles every service shares, e.g. "Citizen", "VLE". They come from the claims only:
        /// never looked up in or synced with the directory, and a person holding only these is not refreshed there.
        /// </summary>
        public List<string> ClaimRoles { get; set; } = new();

        /// <summary>
        /// Sikkim GO roles (any names) that make a person this application's super administrator: always accepted,
        /// independent of the directory, and given the built-in role <see cref="ATOGRegistration.Application.Helpers.AppRoles.SuperAdmin"/>
        /// that passes every permission check. None listed = "Super Admin". (Empty by default on purpose: configuration
        /// binding adds to a list's defaults, so a default here could never be replaced.)
        /// </summary>
        public List<string> SuperAdminRoles { get; set; } = new();

        /// <summary>Roles accepted by prefix, e.g. "ATOGRegistration " (ATOGRegistration Admin, ATOGRegistration DC ...).</summary>
        public List<string> RolePrefixes { get; set; } = new();

        /// <summary>
        /// Roles accepted when the workflow directory synced from Sikkim GO lists them (active): the roles Sikkim GO
        /// gives this application's client, whatever their names.
        /// </summary>
        public bool DirectoryRoles { get; set; }

        /// <summary>
        /// Sikkim GO is the server the workflow directory syncs from ("Workflow:Directory:Sso"): each sign-in refreshes the
        /// person there (officers the workflow assigns work to), and a person blocked there is refused.
        /// </summary>
        public bool SyncDirectory { get; set; } = true;

        /// <summary>How long Sikkim GO's user info for an access token is reused (never past the token's expiry).</summary>
        public int UserInfoCacheMinutes { get; set; } = 10;

        /// <summary>Set up with at least one check that ties tokens to this application: client ids or required scopes.</summary>
        public bool IsConfigured =>
            Uri.TryCreate(Authority, UriKind.Absolute, out _)
            && (ClientIds.Any(c => !string.IsNullOrWhiteSpace(c)) || RequiredScopes.Any(s => !string.IsNullOrWhiteSpace(s)));

        /// <summary>A Sikkim GO role listed in <see cref="SuperAdminRoles"/>.</summary>
        public bool IsSuperAdminRole(string role)
        {
            if (string.IsNullOrWhiteSpace(role))
                return false;
            var names = SuperAdminRoles.Where(r => !string.IsNullOrWhiteSpace(r)).Select(r => r.Trim()).ToList();
            if (names.Count == 0)
                names.Add(AppRoles.SuperAdmin);
            return names.Contains(role.Trim(), StringComparer.OrdinalIgnoreCase);
        }

        /// <summary>A public role (<see cref="ClaimRoles"/>), which the directory never holds.</summary>
        public bool IsPublicRole(string role) =>
            !string.IsNullOrWhiteSpace(role)
            && ClaimRoles.Any(r => !string.IsNullOrWhiteSpace(r) && string.Equals(r.Trim(), role.Trim(), StringComparison.OrdinalIgnoreCase));

        /// <summary>
        /// Whether a Sikkim GO role belongs to this application (see <see cref="ClaimRoles"/>); directoryRoles are the
        /// active roles of the synced directory, used when <see cref="DirectoryRoles"/> is on.
        /// </summary>
        public bool AcceptsRole(string role, IReadOnlyCollection<string>? directoryRoles = null)
        {
            if (string.IsNullOrWhiteSpace(role))
                return false;
            if (IsSuperAdminRole(role))
                return true;
            var names = ClaimRoles.Where(r => !string.IsNullOrWhiteSpace(r)).Select(r => r.Trim()).ToList();
            var prefixes = RolePrefixes.Where(p => !string.IsNullOrEmpty(p)).ToList();
            if (names.Count == 0 && prefixes.Count == 0 && !DirectoryRoles)
                return true;
            role = role.Trim();
            return names.Contains(role, StringComparer.OrdinalIgnoreCase)
                || prefixes.Any(p => role.StartsWith(p, StringComparison.OrdinalIgnoreCase))
                || (DirectoryRoles && directoryRoles?.Contains(role, StringComparer.OrdinalIgnoreCase) == true);
        }
    }

    /// <summary>The roles that decide which of Sikkim GO's roles are this application's (see <see cref="SsoOptions.DirectoryRoles"/>).</summary>
    public class SsoRoleFilter
    {
        private const string CacheKey = "sso:directory-roles";

        private readonly SsoOptions _options;
        private readonly WorkflowDbContext _directory;
        private readonly ICacheService _cache;

        public SsoRoleFilter(IOptions<SsoOptions> options, WorkflowDbContext directory, ICacheService cache)
        {
            _options = options.Value;
            _directory = directory;
            _cache = cache;
        }

        public async Task<Func<string, bool>> GetAsync(CancellationToken cancellationToken = default)
        {
            if (!_options.DirectoryRoles)
                return role => _options.AcceptsRole(role);

            var roles = await _cache.GetAsync<List<string>>(CacheKey);
            if (roles == null)
            {
                roles = await _directory.utblWfRoles.AsNoTracking().Where(r => r.IsActive).Select(r => r.Name).ToListAsync(cancellationToken);
                await _cache.SetAsync(CacheKey, roles, TimeSpan.FromMinutes(5));
            }
            var known = new HashSet<string>(roles, StringComparer.OrdinalIgnoreCase);
            return role => _options.AcceptsRole(role, known);
        }
    }

    /// <summary>
    /// The API's identity of a Sikkim GO access token: the token's own claims, the profile claims Sikkim GO gives only
    /// through its user info endpoint (its access tokens may carry just the sub), and this application's roles among
    /// Sikkim GO's. Claim names stay Sikkim GO's (sub, name, email, phone_number, role); ClaimTypes.NameIdentifier
    /// repeats the sub for code that reads the user id that way.
    /// </summary>
    public static class SsoPrincipal
    {
        public static ClaimsIdentity Build(IEnumerable<Claim> tokenClaims, IReadOnlyDictionary<string, string[]>? userInfo, Func<string, bool> acceptsRole,
            Func<string, bool>? isSuperAdminRole = null)
        {
            var token = tokenClaims.ToList();
            var claims = token.Where(c => c.Type != SsoClaims.Role && c.Type != ClaimTypes.NameIdentifier).Select(c => new Claim(c.Type, c.Value, c.ValueType, c.Issuer)).ToList();
            var subject = token.First(c => c.Type == SsoClaims.Subject).Value;

            // Profile claims the token does not carry, from the user info (it never overrides the token)
            if (userInfo != null)
                foreach (var (type, values) in userInfo)
                    if (type != SsoClaims.Subject && type != SsoClaims.Role && claims.All(c => c.Type != type))
                        claims.AddRange(values.Where(v => !string.IsNullOrWhiteSpace(v)).Select(v => new Claim(type, v)));

            // A display name always: Sikkim GO's name, else the user name, e-mail or the sub
            if (!claims.Any(c => c.Type == SsoClaims.Name && !string.IsNullOrWhiteSpace(c.Value)))
            {
                var fallback = claims.FirstOrDefault(c => c.Type == SsoClaims.PreferredUsername && !string.IsNullOrWhiteSpace(c.Value))?.Value
                    ?? claims.FirstOrDefault(c => c.Type == SsoClaims.Email && !string.IsNullOrWhiteSpace(c.Value))?.Value
                    ?? subject;
                claims.Add(new Claim(SsoClaims.Name, fallback));
            }

            var roles = token.Where(c => c.Type == SsoClaims.Role).Select(c => c.Value)
                .Concat(userInfo?.GetValueOrDefault(SsoClaims.Role) ?? Array.Empty<string>())
                .Where(acceptsRole)
                .Select(r => r.Trim())
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToList();
            // The built-in Super Admin comes only from Sso:SuperAdminRoles: a Sikkim GO role that merely has its name (when
            // another name is configured) is not it
            if (isSuperAdminRole != null)
                roles.RemoveAll(r => string.Equals(r, AppRoles.SuperAdmin, StringComparison.OrdinalIgnoreCase) && !isSuperAdminRole(r));
            // Sikkim GO's super administrator role (configurable name) is this application's built-in Super Admin
            if (isSuperAdminRole != null && roles.Any(isSuperAdminRole) && !roles.Contains(AppRoles.SuperAdmin, StringComparer.OrdinalIgnoreCase))
                roles.Add(AppRoles.SuperAdmin);
            claims.AddRange(roles.Select(r => new Claim(SsoClaims.Role, r)));
            claims.Add(new Claim(ClaimTypes.NameIdentifier, subject));

            return new ClaimsIdentity(claims, SsoOptions.Scheme, SsoClaims.Name, SsoClaims.Role);
        }
    }

    /// <summary>
    /// Sikkim GO's user info for an access token (endpoint from its discovery document): every claim, a string or an
    /// array each. Kept in the cache per token, so a token costs one call; a failed call is not kept.
    /// </summary>
    public class SsoUserInfo
    {
        public const string HttpClientName = "ATOGRegistration.Sso";

        private readonly SsoOptions _options;
        private readonly IOptionsMonitor<JwtBearerOptions> _bearer;
        private readonly IHttpClientFactory _http;
        private readonly ICacheService _cache;
        private readonly ILogger<SsoUserInfo> _logger;

        public SsoUserInfo(IOptions<SsoOptions> options, IOptionsMonitor<JwtBearerOptions> bearer, IHttpClientFactory http, ICacheService cache, ILogger<SsoUserInfo> logger)
        {
            _options = options.Value;
            _bearer = bearer;
            _http = http;
            _cache = cache;
            _logger = logger;
        }

        public async Task<Dictionary<string, string[]>?> GetAsync(string accessToken, DateTime expiresUtc, CancellationToken cancellationToken = default)
        {
            if (string.IsNullOrWhiteSpace(accessToken))
                return null;

            var key = "sso:userinfo:" + Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(accessToken)));
            var cached = await _cache.GetAsync<Dictionary<string, string[]>>(key);
            if (cached != null)
                return cached;

            var info = await ReadAsync(accessToken, cancellationToken);
            var lifetime = TimeSpan.FromMinutes(Math.Max(0, _options.UserInfoCacheMinutes));
            var untilExpiry = expiresUtc - DateTime.UtcNow;
            if (untilExpiry < lifetime)
                lifetime = untilExpiry;
            if (info != null && lifetime > TimeSpan.Zero)
                await _cache.SetAsync(key, info, lifetime);
            return info;
        }

        private async Task<Dictionary<string, string[]>?> ReadAsync(string accessToken, CancellationToken cancellationToken)
        {
            try
            {
                var manager = _bearer.Get(SsoOptions.Scheme).ConfigurationManager;
                if (manager == null)
                    return null;
                var configuration = await manager.GetConfigurationAsync(cancellationToken);
                if (string.IsNullOrWhiteSpace(configuration.UserInfoEndpoint))
                    return null;

                using var request = new HttpRequestMessage(HttpMethod.Get, configuration.UserInfoEndpoint);
                request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);
                using var response = await _http.CreateClient(HttpClientName).SendAsync(request, cancellationToken);
                if (!response.IsSuccessStatusCode)
                {
                    _logger.LogWarning("{Provider} user info answered {Status}", _options.Name, (int)response.StatusCode);
                    return null;
                }

                using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync(cancellationToken));
                var values = new Dictionary<string, string[]>(StringComparer.Ordinal);
                foreach (var property in json.RootElement.EnumerateObject())
                {
                    var value = property.Value;
                    string[]? texts = value.ValueKind switch
                    {
                        JsonValueKind.String => new[] { value.GetString()! },
                        JsonValueKind.Array => value.EnumerateArray().Where(v => v.ValueKind == JsonValueKind.String).Select(v => v.GetString()!).ToArray(),
                        JsonValueKind.True or JsonValueKind.False or JsonValueKind.Number => new[] { value.GetRawText() },
                        _ => null
                    };
                    if (texts is { Length: > 0 })
                        values[property.Name] = texts;
                }
                return values;
            }
            catch (Exception ex) when (ex is HttpRequestException or JsonException or InvalidOperationException or TaskCanceledException && !cancellationToken.IsCancellationRequested)
            {
                _logger.LogWarning(ex, "{Provider} user info could not be read", _options.Name);
                return null;
            }
        }
    }

    public class SsoSessionService : ISsoSessionService
    {
        private readonly SsoOptions _options;
        private readonly IServiceProvider _services;
        private readonly WorkflowDbContext _workflowDb;
        private readonly ApplicationDbContext _db;
        private readonly ILogger<SsoSessionService> _logger;

        public SsoSessionService(IOptions<SsoOptions> options, IServiceProvider services, WorkflowDbContext workflowDb, ApplicationDbContext db,
            ILogger<SsoSessionService> logger)
        {
            _options = options.Value;
            _services = services;
            _workflowDb = workflowDb;
            _db = db;
            _logger = logger;
        }

        public string ProviderName => string.IsNullOrWhiteSpace(_options.Name) ? "the single sign-on" : _options.Name;

        public async Task<Result<SsoSessionDto>> StartSessionAsync(ClaimsPrincipal user, CancellationToken cancellationToken = default)
        {
            var subject = SsoClaims.Value(user, SsoClaims.Subject);
            if (subject == null)
                return Result<SsoSessionDto>.Fail("The sign-in gave no identity.");

            var name = SsoClaims.Value(user, SsoClaims.Name);
            var email = SsoClaims.Value(user, SsoClaims.Email);
            var phone = SsoClaims.Value(user, SsoClaims.PhoneNumber);

            // Staff are refreshed in the directory; public roles (Citizen, VLE) and the super administrator are not kept there
            var roles = UserRoleClaims.GetRoles(user);
            var directoryPerson = roles.Count == 0 || roles.Any(r => !_options.IsPublicRole(r) && !_options.IsSuperAdminRole(r)
                && !string.Equals(r, AppRoles.SuperAdmin, StringComparison.OrdinalIgnoreCase));
            if (_options.SyncDirectory && directoryPerson
                && await RefreshFromDirectoryAsync(subject, name, email, phone, cancellationToken) == DirectoryStanding.Blocked)
                return Result<SsoSessionDto>.Fail($"Your {ProviderName} account is blocked. Ask the help desk.");

            var userName = SsoClaims.Value(user, SsoClaims.PreferredUsername) ?? name ?? email ?? subject;
            await SaveProfileAsync(subject, name ?? userName, SsoClaims.Value(user, SsoClaims.PreferredUsername), email, phone, cancellationToken);
            _logger.LogInformation("{Subject} signed in through {Provider}", subject, ProviderName);
            return Result<SsoSessionDto>.Succeed(new SsoSessionDto
            {
                UserId = subject,
                UserName = userName,
                ProfileName = name ?? userName,
                Email = email,
                PhoneNumber = phone,
                CscId = SsoClaims.Value(user, SsoClaims.CscId),
                Roles = roles.ToArray()
            });
        }

        /// <summary>
        /// Keeps what Sikkim GO said about the person (utblUserProfiles) for lists, payments and SMS while they are not
        /// signed in: overwritten at every sign-in, never an account.
        /// </summary>
        private async Task SaveProfileAsync(string subject, string name, string? userName, string? email, string? phone, CancellationToken cancellationToken)
        {
            var profile = await _db.utblUserProfiles.FirstOrDefaultAsync(p => p.UserId == subject, cancellationToken);
            if (profile == null)
                _db.utblUserProfiles.Add(profile = new utblUserProfile { UserId = subject });
            profile.Name = Cut(name, 200)!;
            profile.UserName = Cut(userName, 256);
            profile.Email = Cut(email, 256);
            profile.PhoneNumber = Cut(phone, 20);
            profile.LastSignInOn = DateTime.UtcNow;
            try
            {
                await _db.SaveChangesAsync(cancellationToken);
            }
            catch (DbUpdateException ex)
            {
                // Two sign-ins at once: the other one saved the same profile
                _logger.LogWarning(ex, "The profile of {Subject} was not saved", subject);
                _db.ChangeTracker.Clear();
            }
        }

        private static string? Cut(string? value, int length) => value == null || value.Length <= length ? value : value[..length];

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
