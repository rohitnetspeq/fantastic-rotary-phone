using Microsoft.Extensions.Options;
using System.Collections.Concurrent;
using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace ATOGRegistration.Workflow.Services.Directory
{
    /// <summary>
    /// The sign-on server the built-in directory copies users and roles from (configuration section
    /// "Workflow:Directory:Sso"). The host calls it as its own SSO client: by default with a client_credentials access
    /// token (scope "sso.directory"), or with HTTP Basic when <see cref="Auth"/> is "Basic". The server returns only that
    /// client's roles and the users holding them. See docs/sso_directory_api.md.
    /// </summary>
    public class SsoDirectoryOptions
    {
        public const string SectionName = "Workflow:Directory:Sso";

        /// <summary>Sign-on server address, e.g. https://sso.sikkim.gov.in.</summary>
        public string? Authority { get; set; }

        /// <summary>Where the directory API is; Authority when empty.</summary>
        public string? ApiBaseUrl { get; set; }

        /// <summary>The service's own SSO client (Clients.ClientId) and its plain secret.</summary>
        public string? ClientId { get; set; }
        public string? ClientSecret { get; set; }

        /// <summary>
        /// How the API calls are authenticated: "ClientCredentials" (default) fetches an access token from the token
        /// endpoint and sends it as Bearer; "Basic" sends the client id and secret on every call.
        /// </summary>
        public string Auth { get; set; } = "ClientCredentials";

        /// <summary>The token endpoint for ClientCredentials; Authority + /connect/token when empty.</summary>
        public string? TokenEndpoint { get; set; }

        /// <summary>The scope asked for with ClientCredentials.</summary>
        public string Scope { get; set; } = "sso.directory";

        public int PageSize { get; set; } = 200;

        /// <summary>Minutes between scheduled syncs by the background worker; 0 turns the schedule off.</summary>
        public int SyncIntervalMinutes { get; set; } = 15;

        public int TimeoutSeconds { get; set; } = 30;

        /// <summary>
        /// Lets administrators add users, roles and role assignments on the Users &amp; roles page on top of what the
        /// server sends (they stay in this application only and are never sent to the server). Off: the page is read only.
        /// </summary>
        public bool AllowLocalEdits { get; set; }

        public bool IsConfigured =>
            !string.IsNullOrWhiteSpace(Authority) && !string.IsNullOrWhiteSpace(ClientId) && !string.IsNullOrWhiteSpace(ClientSecret);

        public bool UsesBasic => string.Equals(Auth?.Trim(), "Basic", StringComparison.OrdinalIgnoreCase);

        public string ResolvedTokenEndpoint =>
            string.IsNullOrWhiteSpace(TokenEndpoint) ? Authority!.TrimEnd('/') + "/connect/token" : TokenEndpoint.Trim();
    }

    public class SsoRole
    {
        public string? RoleId { get; set; }
        public string Name { get; set; } = string.Empty;
        public string? Description { get; set; }
        public bool IsActive { get; set; } = true;
    }

    public class SsoUser
    {
        public string UserId { get; set; } = string.Empty;
        public string? FullName { get; set; }
        public string? Email { get; set; }
        public string? PhoneNumber { get; set; }
        public bool IsActive { get; set; } = true;
        public List<string> Roles { get; set; } = new();
    }

    public class SsoUserPage
    {
        public List<SsoUser> Items { get; set; } = new();
        public int Page { get; set; }
        public int PageSize { get; set; }
        public int TotalCount { get; set; }
    }

    public class SsoDirectoryException : Exception
    {
        public SsoDirectoryException(string message, Exception? inner = null) : base(message, inner)
        {
        }
    }

    /// <summary>Calls the sign-on server's directory API (api/v1/directory/*).</summary>
    public class SsoDirectoryClient
    {
        /// <summary>Access tokens per token endpoint + client, reused until a minute before they expire.</summary>
        private static readonly ConcurrentDictionary<string, CachedToken> Tokens = new();
        private static readonly SemaphoreSlim TokenLock = new(1, 1);

        private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
        {
            NumberHandling = JsonNumberHandling.AllowReadingFromString
        };

        private readonly HttpClient _http;
        private readonly SsoDirectoryOptions _options;

        public SsoDirectoryClient(HttpClient http, IOptions<SsoDirectoryOptions> options)
        {
            _http = http;
            _options = options.Value;
            _http.Timeout = TimeSpan.FromSeconds(Math.Max(5, _options.TimeoutSeconds));
        }

        public async Task<List<SsoRole>> GetRolesAsync(CancellationToken cancellationToken = default) =>
            await GetAsync<List<SsoRole>>("roles", cancellationToken) ?? new List<SsoRole>();

        public async Task<SsoUserPage> GetUsersAsync(int page, int pageSize, CancellationToken cancellationToken = default) =>
            await GetAsync<SsoUserPage>($"users?page={page}&pageSize={pageSize}", cancellationToken) ?? new SsoUserPage();

        /// <summary>Null when the server does not know the user or they hold no role of this application.</summary>
        public Task<SsoUser?> GetUserAsync(string userId, CancellationToken cancellationToken = default) =>
            GetAsync<SsoUser>($"users/{Uri.EscapeDataString(userId)}", cancellationToken);

        private async Task<T?> GetAsync<T>(string path, CancellationToken cancellationToken) where T : class
        {
            if (!_options.IsConfigured)
                throw new SsoDirectoryException("The sign-on server is not configured (Workflow:Directory:Sso).");

            var url = (string.IsNullOrWhiteSpace(_options.ApiBaseUrl) ? _options.Authority! : _options.ApiBaseUrl).TrimEnd('/') + "/api/v1/directory/" + path;

            var response = await SendAsync(url, renewToken: false, cancellationToken);
            // A token the server no longer accepts (e.g. its signing key changed): fetch a new one once
            if (response.StatusCode == HttpStatusCode.Unauthorized && !_options.UsesBasic)
            {
                response.Dispose();
                response = await SendAsync(url, renewToken: true, cancellationToken);
            }

            using (response)
            {
                if (response.StatusCode == HttpStatusCode.Unauthorized)
                    throw new SsoDirectoryException(_options.UsesBasic
                        ? "The sign-on server refused the client id and secret (401). Check Workflow:Directory:Sso:ClientId and ClientSecret."
                        : "The sign-on server refused the access token (401). Check that the client is registered and enabled.");
                if (response.StatusCode == HttpStatusCode.NotFound)
                    return null;

                var body = await response.Content.ReadAsStringAsync(cancellationToken);
                if (response.StatusCode == HttpStatusCode.Forbidden)
                    throw new SsoDirectoryException($"The sign-on server refused the call (403 {ErrorText(body)}). "
                        + $"The client needs the client_credentials grant and the '{_options.Scope}' scope.");
                if (!response.IsSuccessStatusCode)
                    throw new SsoDirectoryException($"The sign-on server answered {(int)response.StatusCode} for {path}: {Trim(body)}");

                var envelope = JsonSerializer.Deserialize<Envelope<T>>(body, Json)
                    ?? throw new SsoDirectoryException($"The sign-on server returned an empty answer for {path}.");
                if (!envelope.Success)
                    throw new SsoDirectoryException($"The sign-on server reported an error for {path}: {envelope.Error?.Message ?? envelope.Error?.Code ?? "unknown"}");
                return envelope.Data;
            }
        }

        private async Task<HttpResponseMessage> SendAsync(string url, bool renewToken, CancellationToken cancellationToken)
        {
            using var request = new HttpRequestMessage(HttpMethod.Get, url);
            request.Headers.Authorization = _options.UsesBasic
                ? new AuthenticationHeaderValue("Basic", BasicCredentials(_options))
                : new AuthenticationHeaderValue("Bearer", await AccessTokenAsync(renewToken, cancellationToken));
            request.Headers.Add("X-Correlation-Id", Guid.NewGuid().ToString());
            try
            {
                return await _http.SendAsync(request, cancellationToken);
            }
            catch (HttpRequestException ex)
            {
                throw new SsoDirectoryException($"The sign-on server could not be reached: {ex.Message}", ex);
            }
        }

        /// <summary>This service's client_credentials access token (POST token endpoint, client id and secret as HTTP Basic).</summary>
        private async Task<string> AccessTokenAsync(bool renew, CancellationToken cancellationToken)
        {
            var key = _options.ResolvedTokenEndpoint + "|" + _options.ClientId + "|" + _options.Scope;
            if (!renew && Tokens.TryGetValue(key, out var cached) && cached.ExpiresOn > DateTime.UtcNow)
                return cached.Value;

            await TokenLock.WaitAsync(cancellationToken);
            try
            {
                if (!renew && Tokens.TryGetValue(key, out cached) && cached.ExpiresOn > DateTime.UtcNow)
                    return cached.Value;

                using var request = new HttpRequestMessage(HttpMethod.Post, _options.ResolvedTokenEndpoint)
                {
                    Content = new FormUrlEncodedContent(new Dictionary<string, string>
                    {
                        ["grant_type"] = "client_credentials",
                        ["scope"] = _options.Scope
                    })
                };
                request.Headers.Authorization = new AuthenticationHeaderValue("Basic", BasicCredentials(_options));

                HttpResponseMessage response;
                try
                {
                    response = await _http.SendAsync(request, cancellationToken);
                }
                catch (HttpRequestException ex)
                {
                    throw new SsoDirectoryException($"The sign-on server's token endpoint could not be reached: {ex.Message}", ex);
                }

                using (response)
                {
                    var body = await response.Content.ReadAsStringAsync(cancellationToken);
                    if (!response.IsSuccessStatusCode)
                        throw new SsoDirectoryException($"The sign-on server gave no access token ({(int)response.StatusCode} {ErrorText(body)}). "
                            + "Check Workflow:Directory:Sso:ClientId and ClientSecret, and that the client has the client_credentials grant "
                            + $"and the '{_options.Scope}' scope.");

                    var token = JsonSerializer.Deserialize<TokenResponse>(body, Json);
                    if (string.IsNullOrWhiteSpace(token?.AccessToken))
                        throw new SsoDirectoryException("The sign-on server's token answer has no access token.");

                    Tokens[key] = new CachedToken(token.AccessToken, DateTime.UtcNow.AddSeconds(Math.Max(0, token.ExpiresIn - 60)));
                    return token.AccessToken;
                }
            }
            finally
            {
                TokenLock.Release();
            }
        }

        /// <summary>The error of an OAuth answer ({ error }) or of the API envelope ({ error: { code } }), else the body's start.</summary>
        private static string ErrorText(string body)
        {
            try
            {
                using var json = JsonDocument.Parse(body);
                if (json.RootElement.ValueKind == JsonValueKind.Object && json.RootElement.TryGetProperty("error", out var error))
                {
                    if (error.ValueKind == JsonValueKind.String)
                        return error.GetString() ?? string.Empty;
                    if (error.ValueKind == JsonValueKind.Object && error.TryGetProperty("code", out var code) && code.ValueKind == JsonValueKind.String)
                        return code.GetString() ?? string.Empty;
                }
            }
            catch (JsonException)
            {
            }
            return Trim(body);
        }

        /// <summary>HTTP Basic: base64("client_id:client_secret"); the server splits at the first ':'.</summary>
        internal static string BasicCredentials(SsoDirectoryOptions options) =>
            Convert.ToBase64String(Encoding.UTF8.GetBytes(options.ClientId + ":" + options.ClientSecret));

        private static string Trim(string value) => value.Length > 300 ? value[..300] + "…" : value;

        private sealed record CachedToken(string Value, DateTime ExpiresOn);

        private sealed class TokenResponse
        {
            [JsonPropertyName("access_token")]
            public string? AccessToken { get; set; }

            [JsonPropertyName("expires_in")]
            public int ExpiresIn { get; set; }
        }

        /// <summary>The sign-on server's response shape: { success, data, error: { code, message }, meta }.</summary>
        private sealed class Envelope<T>
        {
            public bool Success { get; set; }
            public T? Data { get; set; }
            public EnvelopeError? Error { get; set; }
        }

        private sealed class EnvelopeError
        {
            public string? Code { get; set; }
            public string? Message { get; set; }
        }
    }
}
