using ATOGRegistration.CMS.Models;

namespace ATOGRegistration.CMS.Interfaces
{
    public interface ILandingSectionService
    {
        Task<IReadOnlyList<LandingSectionDto>> GetAllAsync(string actor, CancellationToken cancellationToken);
        Task<LandingSectionDto?> GetDraftAsync(string key, CancellationToken cancellationToken);
        Task<LandingSectionDto> CreateAsync(SaveLandingSectionRequest request, string actor, CancellationToken cancellationToken);
        Task<LandingSectionDto> SaveAsync(string key, SaveLandingSectionRequest request, string actor, CancellationToken cancellationToken);
        Task PublishAsync(string key, string version, string actor, CancellationToken cancellationToken);
        Task DeleteAsync(string key, string version, CancellationToken cancellationToken);
        Task<IReadOnlyList<PublishedLandingSectionDto>> GetPublishedAsync(CancellationToken cancellationToken);
    }
}
