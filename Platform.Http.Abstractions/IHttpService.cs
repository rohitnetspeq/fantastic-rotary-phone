using Microsoft.AspNetCore.Http;
using Platform.Shared.Models;

namespace Platform.Http.Abstractions
{
    public interface IHttpService
    {
        Task<T?> GetAsync<T>(string url, CancellationToken cancellationToken = default);
        Task<T?> PostAsync<T>(string url, object payload, CancellationToken cancellationToken = default);
        Task<T?> DeleteAsync<T>(string url, CancellationToken cancellationToken = default);
        Task<T?> PutAsync<T>(string url, object payload, CancellationToken cancellationToken = default);
        Task<FileResponseDto?> GetFileAsync(string url, CancellationToken cancellationToken = default);
        Task<T?> UploadFileAsync<T>(string url, IFormFile file, CancellationToken cancellationToken = default);
    }
}
