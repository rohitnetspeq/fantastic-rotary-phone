using Microsoft.Extensions.Options;
using ATOGRegistration.SsoServices.Models;
using System.Collections.Concurrent;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace ATOGRegistration.SsoServices.Services
{
    /// <summary>
    /// Calls the sign-on server's service APIs (api/v1/notifications, api/v1/statistics) as this service's SSO client.
    /// The client_credentials token is cached until a minute before it expires and renewed once on a 401.
    /// </summary>
    public class SsoServiceApiClient
    {
        public const string HttpClientName = "SsoServices";
        public const string NotificationsScope = "sso.notifications";
        public const string StatisticsScope = "sso.statistics";

        private static readonly ConcurrentDictionary<string, (string Value, DateTime ExpiresOn)> Tokens = new();
        private static readonly SemaphoreSlim TokenLock = new(1, 1);

        private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
        {
            DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
            NumberHandling = JsonNumberHandling.AllowReadingFromString
        };

        private readonly HttpClient _http;
        private readonly SsoServicesOptions _options;

        public SsoServiceApiClient(IHttpClientFactory httpClientFactory, IOptions<SsoServicesOptions> options)
        {
            _http = httpClientFactory.CreateClient(HttpClientName);
            _options = options.Value;
        }

        /// <summary>POST api/v1/notifications with the row's idempotency key and correlation id.</summary>
        public Task<SsoCallResult> SendNotificationAsync(utblSsoNotification row, CancellationToken cancellationToken = default)
        {
            var body = new
            {
                citizenId = row.CitizenId,
                title = row.Title,
                message = row.Message,
                status = row.Status,
                clientName = row.ClientName,
                applicationReferenceNumber = row.ApplicationReferenceNumber,
                category = row.Category,
                notificationType = row.NotificationType,
                priority = row.Priority,
                serviceId = row.ServiceId,
                redirectLink = row.RedirectLink,
                deepLink = row.DeepLink
            };
            var headers = new Dictionary<string, string>
            {
                ["Idempotency-Key"] = row.IdempotencyKey,
                ["X-Correlation-Id"] = row.CorrelationId
            };
            return PostAsync("api/v1/notifications", NotificationsScope, body, headers, "notificationId", "status", cancellationToken);
        }

        /// <summary>POST api/v1/statistics: upserts the counts of one service.</summary>
        public Task<SsoCallResult> SendStatisticsAsync(int serviceId, SsoServiceCounts counts, string? sourceService, CancellationToken cancellationToken = default)
        {
            var body = new
            {
                serviceId,
                applicationsReceived = counts.Received,
                applicationsProcessing = counts.Processing,
                applicationsApproved = counts.Approved,
                applicationsRejected = counts.Rejected,
                sourceService
            };
            var headers = new Dictionary<string, string> { ["X-Correlation-Id"] = Guid.NewGuid().ToString("N") };
            return PostAsync("api/v1/statistics", StatisticsScope, body, headers, "id", "stored", cancellationToken);
        }

        private async Task<SsoCallResult> PostAsync(string path, string scope, object body, Dictionary<string, string> headers,
            string idField, string outcomeField, CancellationToken cancellationToken)
        {
            if (!_options.IsConfigured)
                return new SsoCallResult { ErrorCode = "NOT_CONFIGURED", ErrorMessage = "SsoServices:Authority is not set.", Retry = true };

            var url = _options.ResolvedApiBaseUrl + "/" + path;
            try
            {
                var response = await SendAsync(url, scope, body, headers, renewToken: false, cancellationToken);
                // A token the server no longer accepts (e.g. its signing key changed): fetch a new one once
                if (response.StatusCode == HttpStatusCode.Unauthorized && UsesToken)
                {
                    response.Dispose();
                    response = await SendAsync(url, scope, body, headers, renewToken: true, cancellationToken);
                }
                using (response)
                    return await ReadAsync(response, idField, outcomeField, cancellationToken);
            }
            catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or TokenException)
            {
                if (cancellationToken.IsCancellationRequested)
                    throw;
                return new SsoCallResult { ErrorCode = "UNREACHABLE", ErrorMessage = ex.Message, Retry = true };
            }
        }

        private bool UsesToken => _options.UseToken && _options.HasClient;

        private async Task<HttpResponseMessage> SendAsync(string url, string scope, object body, Dictionary<string, string> headers,
            bool renewToken, CancellationToken cancellationToken)
        {
            using var request = new HttpRequestMessage(HttpMethod.Post, url) { Content = JsonContent.Create(body, options: Json) };
            if (UsesToken)
                request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", await AccessTokenAsync(scope, renewToken, cancellationToken));
            foreach (var (name, value) in headers)
                request.Headers.TryAddWithoutValidation(name, value);
            return await _http.SendAsync(request, cancellationToken);
        }

        private static async Task<SsoCallResult> ReadAsync(HttpResponseMessage response, string idField, string outcomeField, CancellationToken cancellationToken)
        {
            var status = (int)response.StatusCode;
            var text = await response.Content.ReadAsStringAsync(cancellationToken);
            string? errorCode = null, errorMessage = null, id = null, outcome = null;
            var success = response.IsSuccessStatusCode;
            try
            {
                using var json = JsonDocument.Parse(string.IsNullOrWhiteSpace(text) ? "{}" : text);
                var root = json.RootElement;
                if (root.ValueKind == JsonValueKind.Object)
                {
                    if (root.TryGetProperty("success", out var s) && s.ValueKind is JsonValueKind.False)
                        success = false;
                    if (root.TryGetProperty("data", out var data) && data.ValueKind == JsonValueKind.Object)
                    {
                        id = Text(data, idField) ?? Text(data, "notificationId");
                        outcome = Text(data, outcomeField) ?? Text(data, "status");
                    }
                    if (root.TryGetProperty("error", out var error) && error.ValueKind == JsonValueKind.Object)
                    {
                        errorCode = Text(error, "code");
                        errorMessage = Text(error, "message");
                    }
                    // Plain answers without the envelope ({ stored: "created" })
                    outcome ??= Text(root, outcomeField);
                    errorMessage ??= Text(root, "message") ?? Text(root, "title");
                }
            }
            catch (JsonException)
            {
                errorMessage = Trim(text);
            }

            return new SsoCallResult
            {
                StatusCode = status,
                Success = success,
                Id = id,
                Outcome = outcome,
                ErrorCode = errorCode ?? (success ? null : "HTTP_" + status),
                ErrorMessage = errorMessage,
                // 400 / 422: the request itself is wrong; 401 / 403: the client's set-up (retried, it may be fixed)
                Retry = !success && status is not (400 or 404 or 422)
            };
        }

        /// <summary>This service's client_credentials token for <paramref name="scope"/> (client id and secret as HTTP Basic).</summary>
        private async Task<string> AccessTokenAsync(string scope, bool renew, CancellationToken cancellationToken)
        {
            var key = _options.ResolvedTokenEndpoint + "|" + _options.ClientId + "|" + scope;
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
                        ["scope"] = scope
                    })
                };
                request.Headers.Authorization = new AuthenticationHeaderValue("Basic",
                    Convert.ToBase64String(Encoding.UTF8.GetBytes(
                        Uri.EscapeDataString(_options.ClientId!) + ":" + Uri.EscapeDataString(_options.ClientSecret!))));

                using var response = await _http.SendAsync(request, cancellationToken);
                var body = await response.Content.ReadAsStringAsync(cancellationToken);
                if (!response.IsSuccessStatusCode)
                    throw new TokenException($"The token endpoint answered {(int)response.StatusCode}: {Trim(body)}");

                using var json = JsonDocument.Parse(body);
                var token = Text(json.RootElement, "access_token")
                    ?? throw new TokenException("The token endpoint returned no access_token.");
                var seconds = json.RootElement.TryGetProperty("expires_in", out var e) && e.TryGetInt32(out var s) ? s : 3600;
                Tokens[key] = (token, DateTime.UtcNow.AddSeconds(Math.Max(60, seconds) - 60));
                return token;
            }
            finally
            {
                TokenLock.Release();
            }
        }

        private static string? Text(JsonElement element, string name)
        {
            foreach (var property in element.EnumerateObject())
                if (string.Equals(property.Name, name, StringComparison.OrdinalIgnoreCase))
                    return property.Value.ValueKind switch
                    {
                        JsonValueKind.String => property.Value.GetString(),
                        JsonValueKind.Number or JsonValueKind.True or JsonValueKind.False => property.Value.GetRawText(),
                        _ => null
                    };
            return null;
        }

        private static string Trim(string text) => text.Length <= 300 ? text : text[..300] + "…";

        private sealed class TokenException : Exception
        {
            public TokenException(string message) : base(message)
            {
            }
        }
    }
}
