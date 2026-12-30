using Microsoft.AspNetCore.Http;

namespace ATOGRegistration.CMS.Interfaces
{
    public sealed record LandingAssetUploadDto(string Key, string FileName, string ContentType, long Length, string PublishedUrl);

    public interface ILandingAssetService
    {
        Task<LandingAssetUploadDto> UploadDraftAsync(string sectionKey, IFormFile file, string actor, CancellationToken cancellationToken);
        Task PromoteDraftAsync(string sectionKey, CancellationToken cancellationToken);
        Task<(string FileName, string ContentType, byte[] Content)?> GetPublishedAsync(string assetKey, CancellationToken cancellationToken);
    }
}
