using Microsoft.AspNetCore.Authentication;
using ATOGRegistration.Application.DTOs;
using ATOGRegistration.Http.Abstractions;
using ATOGRegistration.Shared.Models;
using ATOGRegistration.Web.Middleware;
using System.Collections.Concurrent;
using System.Net;
using System.Net.Http.Headers;
using System.Security.Claims;
using System.Text;
using System.Text.Json;


namespace ATOGRegistration.Web.Services
{

    public class HttpService : IHttpService
    {
        private record RefreshedTokenEntry(
            string AccessToken,
            string? RefreshToken,
            DateTime? RefreshTokenExpiration,
            DateTime CachedAt
        );

        private static readonly JsonSerializerOptions SerializerOptions = new()
        {
            PropertyNameCaseInsensitive = true
        };

        private static readonly SemaphoreSlim RefreshLock = new(1, 1);
        private static readonly ConcurrentDictionary<string, RefreshedTokenEntry> RecentRefreshes = new();

        private readonly HttpClient _httpClient;
        private readonly IHttpContextAccessor _httpContextAccessor;
        public HttpService(HttpClient httpClient, IHttpContextAccessor httpContextAccessor)
        {
            _httpClient = httpClient;
            _httpContextAccessor = httpContextAccessor;
        }
        public Task<T?> DeleteAsync<T>(string url, CancellationToken cancellationToken = default) =>
        SendAsync<T>(HttpMethod.Delete, url, null, cancellationToken);

        public Task<T?> GetAsync<T>(string url, CancellationToken cancellationToken = default) =>
        SendAsync<T>(HttpMethod.Get, url, null, cancellationToken);

        public Task<T?> PostAsync<T>(string url, object payload, CancellationToken cancellationToken = default) =>
        SendAsync<T>(HttpMethod.Post, url, payload, cancellationToken);
        public Task<T?> PutAsync<T>(string url, object payload, CancellationToken cancellationToken = default) =>
        SendAsync<T>(HttpMethod.Put, url, payload, cancellationToken);
        public Task<FileResponseDto?> GetFileAsync(string url, CancellationToken cancellationToken = default) =>
            SendFileAsync(HttpMethod.Get, url, cancellationToken);

        private async Task<T?> SendAsync<T>(HttpMethod method, string url, object? payload, CancellationToken cancellationToken)
        {
            var initialAccessToken = await GetCurrentAccessTokenAsync();
            using var request = await BuildRequestAsync(method, url, payload, initialAccessToken);
            using var response = await _httpClient.SendAsync(request, cancellationToken);

            if (response.StatusCode == HttpStatusCode.Unauthorized)
            {
                // Access token may have expired. Attempt refresh and retry once.
                var newAccessToken = await TryRefreshTokenAsync(initialAccessToken, cancellationToken);
                if (!string.IsNullOrWhiteSpace(newAccessToken))
                {
                    using var retryRequest = await BuildRequestAsync(method, url, payload, newAccessToken);
                    using var retryResponse = await _httpClient.SendAsync(retryRequest, cancellationToken);

                    if (retryResponse.StatusCode == HttpStatusCode.Unauthorized)
                    {
                        // Even the renewed token is refused: the session cannot go on
                        throw new UnauthorizedApiException("Your session has ended. Sign in again.", sessionEnded: true);
                    }
                    if (retryResponse.StatusCode == HttpStatusCode.Forbidden)
                    {
                        throw new UnauthorizedApiException(await DeniedMessageAsync(retryResponse, cancellationToken));
                    }

                    var retryResponseText = await retryResponse.Content.ReadAsStringAsync(cancellationToken);
                    if (string.IsNullOrWhiteSpace(retryResponseText))
                    {
                        return default;
                    }

                    return JsonSerializer.Deserialize<T>(retryResponseText, SerializerOptions);
                }

                throw new UnauthorizedApiException("Your session has expired. Sign in again.", sessionEnded: true);
            }

            if (response.StatusCode == HttpStatusCode.Forbidden)
            {
                throw new UnauthorizedApiException(await DeniedMessageAsync(response, cancellationToken));
            }

            var responseText = await response.Content.ReadAsStringAsync(cancellationToken);
            if (string.IsNullOrWhiteSpace(responseText))
            {
                return default;
            }

            // Deserialize both success and error payloads so callers can surface server-side messages.
            return JsonSerializer.Deserialize<T>(responseText, SerializerOptions);
        }

        /// <summary>Why the API refused (e.g. which permission is missing), from its JSON answer; "Access denied." otherwise.</summary>
        private static async Task<string> DeniedMessageAsync(HttpResponseMessage response, CancellationToken cancellationToken)
        {
            try
            {
                var text = await response.Content.ReadAsStringAsync(cancellationToken);
                using var json = JsonDocument.Parse(text);
                foreach (var name in new[] { "message", "Message" })
                {
                    if (json.RootElement.ValueKind == JsonValueKind.Object && json.RootElement.TryGetProperty(name, out var message)
                        && message.ValueKind == JsonValueKind.String && !string.IsNullOrWhiteSpace(message.GetString()))
                        return message.GetString()!;
                }
            }
            catch (Exception)
            {
                // Not JSON: the generic message
            }
            return "Access denied.";
        }
        private Task<HttpRequestMessage> BuildRequestAsync(HttpMethod method, string url, object? payload, string? accessToken = null)
        {
            var request = new HttpRequestMessage(method, url);

            if (!string.IsNullOrWhiteSpace(accessToken))
            {
                request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);
            }

            if (payload is not null)
            {
                var json = JsonSerializer.Serialize(payload);
                request.Content = new StringContent(json, Encoding.UTF8, "application/json");
            }

            return Task.FromResult(request);
        }
        private async Task<FileResponseDto?> SendFileAsync(HttpMethod method, string url, CancellationToken cancellationToken)
        {
            using var request = await BuildRequestAsync(method, url, null);
            using var response = await _httpClient.SendAsync(request, cancellationToken);
            if (response.StatusCode == HttpStatusCode.Unauthorized || response.StatusCode == HttpStatusCode.Forbidden)
            {
                throw new UnauthorizedApiException(await DeniedMessageAsync(response, cancellationToken));
            }
            if (!response.IsSuccessStatusCode)
            {
                return null;
            }
            var fileBytes = await response.Content.ReadAsByteArrayAsync(cancellationToken);
            if (fileBytes.Length == 0)
            {
                return null;
            }
            var contentType = response.Content.Headers.ContentType?.MediaType ?? "application/octet-stream";
            var contentDisposition = response.Content.Headers.ContentDisposition;
            var fileName = contentDisposition?.FileNameStar ?? contentDisposition?.FileName ?? "file";
            fileName = fileName.Trim('"');
            var memoryStream = new MemoryStream(fileBytes);
            return new FileResponseDto
            {
                FileStream = memoryStream,
                ContentType = contentType,
                FileName = fileName
            };
        }

        public async Task<T?> UploadFileAsync<T>(string url, IFormFile file, CancellationToken cancellationToken = default)
        {
            using var request = await BuildFileUploadRequestAsync(url, file);
            using var response = await _httpClient.SendAsync(request, cancellationToken);
            var responseText = await response.Content.ReadAsStringAsync(cancellationToken);
            if (response.StatusCode == HttpStatusCode.Unauthorized || response.StatusCode == HttpStatusCode.Forbidden)
            {
                throw new UnauthorizedApiException(await DeniedMessageAsync(response, cancellationToken));
            }
            if (string.IsNullOrWhiteSpace(responseText))
            {
                return default;
            }
            return JsonSerializer.Deserialize<T>(responseText, SerializerOptions);
        }
        private async Task<HttpRequestMessage> BuildFileUploadRequestAsync(string url, IFormFile file)
        {
            var request = new HttpRequestMessage(HttpMethod.Post, url);
            //GET ACCESS TOKEN
            string? token = null;
            var httpContext = _httpContextAccessor.HttpContext;
            if (httpContext is not null)
            {
                var authResult = await httpContext.AuthenticateAsync();
                if (authResult.Succeeded)
                {
                    token = authResult.Principal?.Claims.FirstOrDefault(c => c.Type == "access_token")?.Value;
                }
            }
            if (!string.IsNullOrWhiteSpace(token))
            {
                request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
            }
            ////CREATE MULTIPART FORM DATA
            var content = new MultipartFormDataContent();
            var stream = file.OpenReadStream();
            var fileContent = new StreamContent(stream);
            fileContent.Headers.ContentType = new MediaTypeHeaderValue(string.IsNullOrWhiteSpace(file.ContentType) ? "application/octet-stream" : file.ContentType);
            ////"file" MUST match API parameter:  UploadFile(IFormFile file)
            content.Add(fileContent, "file", file.FileName);
            request.Content = content;
            return request;
        }

        private async Task<string?> GetCurrentAccessTokenAsync()
        {
            var httpContext = _httpContextAccessor.HttpContext;
            if (httpContext is null)
            {
                return null;
            }

            var authResult = await httpContext.AuthenticateAsync();
            var principal = authResult.Principal ?? httpContext.User;
            return principal?.Claims.FirstOrDefault(c => c.Type == "access_token")?.Value;
        }

        private async Task<string?> TryRefreshTokenAsync(string? originalAccessToken, CancellationToken cancellationToken)
        {
            var httpContext = _httpContextAccessor.HttpContext;
            if (httpContext is null)
            {
                return null;
            }

            await RefreshLock.WaitAsync(cancellationToken);
            try
            {
                // 1. Inline cleanup of entries older than 60 seconds
                var cutoff = DateTime.UtcNow.AddSeconds(-60);
                foreach (var entry in RecentRefreshes)
                {
                    if (entry.Value.CachedAt < cutoff)
                    {
                        RecentRefreshes.TryRemove(entry.Key, out _);
                    }
                }

                // 2. Double-check: if this failed access token was already refreshed by another concurrent request,
                // reuse the refreshed tokens directly and avoid calling the API refresh endpoint again.
                if (!string.IsNullOrWhiteSpace(originalAccessToken) && RecentRefreshes.TryGetValue(originalAccessToken, out var existing))
                {
                    await UpdateAuthenticationStateAsync(httpContext, existing.AccessToken, existing.RefreshToken, existing.RefreshTokenExpiration);
                    return existing.AccessToken;
                }

                var authResult = await httpContext.AuthenticateAsync();
                var currentPrincipal = authResult.Principal ?? httpContext.User;
                var refreshToken = currentPrincipal?.Claims.FirstOrDefault(c => c.Type == "refresh_token")?.Value;

                if (string.IsNullOrWhiteSpace(refreshToken))
                {
                    await httpContext.SignOutAsync();
                    return null;
                }

                // Signed in with Sikkim GO: its access token is renewed there, with its refresh token
                if (SsoSignIn.IsSsoSession(currentPrincipal))
                {
                    var renewed = await SsoSignIn.RefreshAsync(httpContext, refreshToken, cancellationToken);
                    if (renewed == null)
                    {
                        await httpContext.SignOutAsync();
                        return null;
                    }
                    if (!string.IsNullOrWhiteSpace(originalAccessToken))
                        RecentRefreshes[originalAccessToken] = new RefreshedTokenEntry(renewed.Value.AccessToken, renewed.Value.RefreshToken, null, DateTime.UtcNow);
                    await UpdateAuthenticationStateAsync(httpContext, renewed.Value.AccessToken, renewed.Value.RefreshToken, null);
                    return renewed.Value.AccessToken;
                }

                // Call the API refresh endpoint directly via _httpClient to avoid recursive SendAsync calls
                var refreshPayload = new RefreshTokenRequestDto { RefreshToken = refreshToken };
                var jsonPayload = JsonSerializer.Serialize(refreshPayload);
                using var refreshContent = new StringContent(jsonPayload, Encoding.UTF8, "application/json");
                using var refreshResponse = await _httpClient.PostAsync("api/account/refresh-token", refreshContent, cancellationToken);

                if (!refreshResponse.IsSuccessStatusCode)
                {
                    await httpContext.SignOutAsync();
                    return null;
                }

                var refreshResponseText = await refreshResponse.Content.ReadAsStringAsync(cancellationToken);
                var refreshResult = JsonSerializer.Deserialize<ApiResponseDto<TokenDto>>(refreshResponseText, SerializerOptions);

                if (refreshResult == null || !refreshResult.Success || refreshResult.Data == null || string.IsNullOrWhiteSpace(refreshResult.Data.token))
                {
                    await httpContext.SignOutAsync();
                    return null;
                }

                // Store in shared state for other concurrent requests that failed with originalAccessToken
                if (!string.IsNullOrWhiteSpace(originalAccessToken))
                {
                    RecentRefreshes[originalAccessToken] = new RefreshedTokenEntry(
                        refreshResult.Data.token,
                        refreshResult.Data.RefreshToken,
                        refreshResult.Data.RefreshTokenExpiration,
                        DateTime.UtcNow
                    );
                }

                // Update current request's authentication state & cookie
                await UpdateAuthenticationStateAsync(httpContext, refreshResult.Data.token, refreshResult.Data.RefreshToken, refreshResult.Data.RefreshTokenExpiration);

                return refreshResult.Data.token;
            }
            catch
            {
                return null;
            }
            finally
            {
                RefreshLock.Release();
            }
        }

        private static async Task UpdateAuthenticationStateAsync(
            HttpContext httpContext,
            string newAccessToken,
            string? newRefreshToken,
            DateTime? refreshTokenExpiration)
        {
            var authResult = await httpContext.AuthenticateAsync();
            var currentPrincipal = authResult.Principal ?? httpContext.User;

            var updatedClaims = new List<Claim>();
            if (currentPrincipal != null)
            {
                foreach (var claim in currentPrincipal.Claims)
                {
                    if (claim.Type != "access_token" && claim.Type != "refresh_token" && claim.Type != "refresh_token_expiration")
                    {
                        updatedClaims.Add(claim);
                    }
                }
            }

            updatedClaims.Add(new Claim("access_token", newAccessToken));
            if (!string.IsNullOrWhiteSpace(newRefreshToken))
            {
                updatedClaims.Add(new Claim("refresh_token", newRefreshToken));
            }
            if (refreshTokenExpiration.HasValue)
            {
                updatedClaims.Add(new Claim("refresh_token_expiration", refreshTokenExpiration.Value.ToString("o")));
            }

            var identity = new ClaimsIdentity(updatedClaims, currentPrincipal?.Identity?.AuthenticationType ?? "login");
            var newPrincipal = new ClaimsPrincipal(identity);

            var authProperties = authResult.Properties ?? new AuthenticationProperties();
            authProperties.AllowRefresh = true;
            // A password login's cookie lasts as long as its refresh token; a Sikkim GO one stays a browser session
            if (refreshTokenExpiration.HasValue)
            {
                authProperties.IsPersistent = true;
                authProperties.ExpiresUtc = refreshTokenExpiration.Value;
            }

            httpContext.User = newPrincipal;
            await httpContext.SignInAsync(newPrincipal, authProperties);
        }
    }

}

