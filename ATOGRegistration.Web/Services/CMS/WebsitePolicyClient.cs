using ATOGRegistration.Http.Abstractions;
using ATOGRegistration.Shared.Models;
using ATOGRegistration.Web.Models.CMS;

namespace ATOGRegistration.Web.Services.CMS
{
    public class WebsitePolicyClient
    {
        private readonly IHttpService _http;
        public WebsitePolicyClient(IHttpService http) => _http = http;

        private static string Url(string path) => $"api/website-policies/{path}";

        public async Task<IReadOnlyList<PublishedWebsitePolicy>> PublishedAsync(CancellationToken cancellationToken)
        {
            var response = await _http.GetAsync<ApiResponseDto<List<PublishedWebsitePolicy>>>(Url("published"), cancellationToken);
            if (response is not { Success: true, Data: not null })
                throw new InvalidOperationException(response?.Message ?? "Published policies could not be loaded.");
            return response.Data;
        }

        public async Task<IReadOnlyList<WebsitePolicyListItem>> ListAsync(CancellationToken cancellationToken)
        {
            var response = await _http.GetAsync<ApiResponseDto<List<WebsitePolicyListItem>>>(Url(""), cancellationToken);
            if (response is not { Success: true, Data: not null })
                throw new InvalidOperationException(response?.Message ?? "Policies could not be loaded.");
            return response.Data;
        }

        public async Task<WebsitePolicyDraft?> DraftAsync(string key, CancellationToken cancellationToken)
        {
            var response = await _http.GetAsync<ApiResponseDto<WebsitePolicyDraft>>(Url($"{Uri.EscapeDataString(key)}/draft"), cancellationToken);
            if (response is not { Success: true })
                throw new InvalidOperationException(response?.Message ?? "The policy draft could not be loaded.");
            return response.Data;
        }

        public async Task<WebsitePolicyDraft> CreateAsync(WebsitePolicyEditModel model, CancellationToken cancellationToken)
        {
            var response = await _http.PostAsync<ApiResponseDto<WebsitePolicyDraft>>(Url(""), model, cancellationToken);
            if (response is not { Success: true, Data: not null })
                throw new InvalidOperationException(response?.Message ?? "The policy could not be created.");
            return response.Data;
        }

        public async Task SaveAsync(WebsitePolicyEditModel model, CancellationToken cancellationToken)
        {
            if (string.IsNullOrEmpty(model.Key)) throw new ArgumentException("A policy key is required.");
            var response = await _http.PostAsync<ApiResponseDto<WebsitePolicyDraft>>(Url($"{Uri.EscapeDataString(model.Key)}/draft"), model, cancellationToken);
            if (response is not { Success: true, Data: not null })
                throw new InvalidOperationException(response?.Message ?? "The policy could not be saved.");
        }

        public async Task PublishAsync(string key, string version, CancellationToken cancellationToken)
        {
            var response = await _http.PostAsync<ApiResponseDto<object>>(Url($"{Uri.EscapeDataString(key)}/publish"), new { Version = version }, cancellationToken);
            if (response is not { Success: true })
                throw new InvalidOperationException(response?.Message ?? "The policy could not be published.");
        }

        public async Task DeleteAsync(string key, string version, CancellationToken cancellationToken)
        {
            var response = await _http.PostAsync<ApiResponseDto<object>>(Url($"{Uri.EscapeDataString(key)}/delete"), new { Version = version }, cancellationToken);
            if (response is not { Success: true })
                throw new InvalidOperationException(response?.Message ?? "The policy could not be deleted.");
        }
    }
}
