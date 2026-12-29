using Microsoft.AspNetCore.Http;
using ATOGRegistration.Http.Abstractions;
using ATOGRegistration.Shared.Models;
using ATOGRegistration.Web.Models.CMS;

namespace ATOGRegistration.Web.Services.CMS
{
    public sealed class LandingSectionClient
    {
        private readonly IHttpService _http;
        public LandingSectionClient(IHttpService http) => _http = http;

        private static string Url(string path) => $"api/landing-sections/{path}";

        public async Task<IReadOnlyList<PublishedLandingSection>> PublishedAsync(CancellationToken cancellationToken)
        {
            var response = await _http.GetAsync<ApiResponseDto<List<PublishedLandingSection>>>(Url("published"), cancellationToken);
            if (response is not { Success: true, Data: not null })
                throw new InvalidOperationException(response?.Message ?? "Published landing sections could not be loaded.");
            return response.Data;
        }

        public async Task<IReadOnlyList<LandingSectionListItem>> ListAsync(CancellationToken cancellationToken)
        {
            var response = await _http.GetAsync<ApiResponseDto<List<LandingSectionListItem>>>(Url(""), cancellationToken);
            if (response is not { Success: true, Data: not null })
                throw new InvalidOperationException(response?.Message ?? "Landing sections could not be loaded.");
            return response.Data;
        }

        public async Task<LandingSectionListItem?> DraftAsync(string key, CancellationToken cancellationToken)
        {
            var response = await _http.GetAsync<ApiResponseDto<LandingSectionListItem>>(Url($"{Uri.EscapeDataString(key)}/draft"), cancellationToken);
            if (response is not { Success: true })
                throw new InvalidOperationException(response?.Message ?? "The landing section draft could not be loaded.");
            return response.Data;
        }

        public async Task<LandingSectionListItem> CreateAsync(LandingSectionEditModel model, CancellationToken cancellationToken)
        {
            var response = await _http.PostAsync<ApiResponseDto<LandingSectionListItem>>(Url(""), model, cancellationToken);
            if (response is not { Success: true, Data: not null })
                throw new InvalidOperationException(response?.Message ?? "The landing section could not be created.");
            return response.Data;
        }

        public async Task<LandingSectionListItem> SaveAsync(LandingSectionEditModel model, CancellationToken cancellationToken)
        {
            if (string.IsNullOrEmpty(model.Key)) throw new ArgumentException("A landing section key is required.");
            var response = await _http.PostAsync<ApiResponseDto<LandingSectionListItem>>(Url($"{Uri.EscapeDataString(model.Key)}/draft"), model, cancellationToken);
            if (response is not { Success: true, Data: not null })
                throw new InvalidOperationException(response?.Message ?? "The landing section could not be saved.");
            return response.Data;
        }

        public async Task<ATOGRegistration.Shared.Models.FileResponseDto?> DownloadAsync(string key, CancellationToken cancellationToken) =>
            await _http.GetFileAsync($"api/landing-assets/{Uri.EscapeDataString(key)}", cancellationToken);

        public async Task<LandingAssetInfoResult?> DraftAssetInfoAsync(string key, string assetKey, CancellationToken cancellationToken)
        {
            var response = await _http.GetAsync<ApiResponseDto<LandingAssetInfoResult>>(
                Url($"{Uri.EscapeDataString(key)}/assets/{Uri.EscapeDataString(assetKey)}/info"), cancellationToken);
            if (response is not { Success: true })
                throw new InvalidOperationException(response?.Message ?? "The draft attachment could not be loaded.");
            return response.Data;
        }

        public Task<FileResponseDto?> DownloadDraftAssetAsync(string key, string assetKey, CancellationToken cancellationToken) =>
            _http.GetFileAsync(Url($"{Uri.EscapeDataString(key)}/assets/{Uri.EscapeDataString(assetKey)}/file"), cancellationToken);

        public async Task<LandingAssetUploadResult?> UploadAsync(string key, IFormFile file, CancellationToken cancellationToken)
        {
            var response = await _http.UploadFileAsync<ApiResponseDto<LandingAssetUploadResult>>($"api/landing-sections/{Uri.EscapeDataString(key)}/assets", file, cancellationToken);
            if (response is not { Success: true, Data: not null })
                throw new InvalidOperationException(response?.Message ?? "The resource file could not be uploaded.");
            return response.Data;
        }

        public async Task PublishAsync(string key, string version, CancellationToken cancellationToken)
        {
            var response = await _http.PostAsync<ApiResponseDto<object>>(Url($"{Uri.EscapeDataString(key)}/publish"), new { Version = version }, cancellationToken);
            if (response is not { Success: true })
                throw new InvalidOperationException(response?.Message ?? "The landing section could not be published.");
        }

        public async Task DeleteAsync(string key, string version, CancellationToken cancellationToken)
        {
            var response = await _http.PostAsync<ApiResponseDto<object>>(Url($"{Uri.EscapeDataString(key)}/delete"), new { Version = version }, cancellationToken);
            if (response is not { Success: true })
                throw new InvalidOperationException(response?.Message ?? "The landing section could not be deleted.");
        }
    }
}
