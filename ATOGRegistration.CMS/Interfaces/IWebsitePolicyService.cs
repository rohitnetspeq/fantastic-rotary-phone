using ATOGRegistration.CMS.Models;

namespace ATOGRegistration.CMS.Interfaces
{
    public interface IWebsitePolicyService
    {
        Task<IReadOnlyList<PublishedPolicyDto>> GetPublishedAsync(CancellationToken cancellationToken);
        Task<IReadOnlyList<PolicyListItemDto>> GetAllAsync(CancellationToken cancellationToken);
        Task<PolicyDraftDto?> GetDraftAsync(string key, CancellationToken cancellationToken);
        Task<PolicyDraftDto> CreateDraftAsync(SavePolicyDraftRequest request, string actor, CancellationToken cancellationToken);
        Task<PolicyDraftDto> SaveDraftAsync(string key, SavePolicyDraftRequest request, string actor, CancellationToken cancellationToken);
        Task PublishAsync(string key, string version, string actor, CancellationToken cancellationToken);
        Task DeleteAsync(string key, string version, CancellationToken cancellationToken);
    }
}
