using Microsoft.EntityFrameworkCore;
using ATOGRegistration.CMS.Data;
using ATOGRegistration.CMS.Interfaces;
using ATOGRegistration.CMS.Models;

namespace ATOGRegistration.CMS.Services
{
    public class WebsitePolicyService : IWebsitePolicyService
    {
        private readonly CmsDbContext _db;
        public WebsitePolicyService(CmsDbContext db) => _db = db;

        public async Task<IReadOnlyList<PublishedPolicyDto>> GetPublishedAsync(CancellationToken cancellationToken)
        {
            return await _db.WebsitePolicies.AsNoTracking()
                .Where(x => x.PublishedAt != null)
                .OrderBy(x => x.PublishedTitle).ThenBy(x => x.Key)
                .Select(x => new PublishedPolicyDto(x.Key, x.PublishedTitle!, x.PublishedHtml!))
                .ToListAsync(cancellationToken);
        }

        public async Task<IReadOnlyList<PolicyListItemDto>> GetAllAsync(CancellationToken cancellationToken)
        {
            var policies = await _db.WebsitePolicies.AsNoTracking()
                .OrderBy(x => x.DraftTitle).ThenBy(x => x.Key)
                .Select(x => new { x.Key, x.DraftTitle, x.UpdatedAt, x.PublishedAt, x.RowVersion })
                .ToListAsync(cancellationToken);
            return policies.Select(x => new PolicyListItemDto(x.Key, x.DraftTitle, x.PublishedAt != null,
                x.UpdatedAt, x.PublishedAt, Convert.ToBase64String(x.RowVersion))).ToList();
        }

        public async Task<PolicyDraftDto?> GetDraftAsync(string key, CancellationToken cancellationToken)
        {
            ValidateKey(key);
            var policy = await _db.WebsitePolicies.AsNoTracking()
                .SingleOrDefaultAsync(x => x.Key == key, cancellationToken);
            return policy == null ? null : ToDraft(policy);
        }

        public async Task<PolicyDraftDto> CreateDraftAsync(SavePolicyDraftRequest request, string actor, CancellationToken cancellationToken)
        {
            ValidateActor(actor);
            var html = ValidateContent(request);
            var policy = new WebsitePolicy { Key = Guid.NewGuid().ToString("N") };
            SetDraft(policy, request.Title, html, actor);
            _db.WebsitePolicies.Add(policy);
            await _db.SaveChangesAsync(cancellationToken);
            return ToDraft(policy);
        }

        public async Task<PolicyDraftDto> SaveDraftAsync(string key, SavePolicyDraftRequest request, string actor, CancellationToken cancellationToken)
        {
            ValidateKey(key);
            ValidateActor(actor);
            var html = ValidateContent(request);
            var policy = await _db.WebsitePolicies.SingleOrDefaultAsync(x => x.Key == key, cancellationToken)
                ?? throw new DbUpdateConcurrencyException("This policy was deleted. Reload the list.");
            _db.Entry(policy).Property(x => x.RowVersion).OriginalValue = ParseVersion(request.Version);
            SetDraft(policy, request.Title, html, actor);
            await _db.SaveChangesAsync(cancellationToken);
            return ToDraft(policy);
        }

        private static string ValidateContent(SavePolicyDraftRequest request)
        {
            if (string.IsNullOrWhiteSpace(request.Title) || request.Title.Length > 200 ||
                string.IsNullOrWhiteSpace(request.Html) || request.Html.Length > 100000)
                throw new ArgumentException("A title and content are required.");
            var html = Sanitize(request.Html);
            if (string.IsNullOrWhiteSpace(html))
                throw new ArgumentException("The policy content is empty after sanitization.");
            return html;
        }

        private static void SetDraft(WebsitePolicy policy, string title, string html, string actor)
        {
            policy.DraftTitle = title.Trim();
            policy.DraftHtml = html;
            policy.UpdatedAt = DateTime.UtcNow;
            policy.UpdatedBy = actor;
        }

        public async Task PublishAsync(string key, string version, string actor, CancellationToken cancellationToken)
        {
            ValidateKey(key);
            ValidateActor(actor);
            var policy = await _db.WebsitePolicies.SingleOrDefaultAsync(x => x.Key == key, cancellationToken)
                ?? throw new KeyNotFoundException("Save a draft before publishing.");
            _db.Entry(policy).Property(x => x.RowVersion).OriginalValue = ParseVersion(version);
            policy.PublishedTitle = policy.DraftTitle;
            policy.PublishedHtml = Sanitize(policy.DraftHtml);
            policy.PublishedAt = DateTime.UtcNow;
            policy.PublishedBy = actor;
            await _db.SaveChangesAsync(cancellationToken);
        }

        public async Task DeleteAsync(string key, string version, CancellationToken cancellationToken)
        {
            ValidateKey(key);
            var policy = await _db.WebsitePolicies.SingleOrDefaultAsync(x => x.Key == key, cancellationToken)
                ?? throw new KeyNotFoundException("This policy no longer exists.");
            _db.Entry(policy).Property(x => x.RowVersion).OriginalValue = ParseVersion(version);
            _db.WebsitePolicies.Remove(policy);
            await _db.SaveChangesAsync(cancellationToken);
        }

        private static string Sanitize(string html) => CmsHtmlSanitizer.Sanitize(html);

        private static PolicyDraftDto ToDraft(WebsitePolicy policy) =>
            new(policy.Key, policy.DraftTitle, policy.DraftHtml, Convert.ToBase64String(policy.RowVersion), policy.PublishedAt != null, policy.PublishedAt);

        private static byte[] ParseVersion(string? version)
        {
            try
            {
                var bytes = Convert.FromBase64String(version ?? string.Empty);
                if (bytes.Length == 8) return bytes;
            }
            catch (FormatException) { }
            throw new ArgumentException("The draft version is invalid. Reload the policy.");
        }

        private static void ValidateKey(string key)
        {
            if (string.IsNullOrEmpty(key) || key.Length > 40 ||
                key.Any(c => !(c >= 'a' && c <= 'z') && !(c >= '0' && c <= '9') && c != '-'))
                throw new ArgumentException("Invalid policy key.");
        }

        private static void ValidateActor(string actor)
        {
            if (string.IsNullOrWhiteSpace(actor) || actor.Length > 450)
                throw new ArgumentException("A valid editor identity is required.");
        }
    }
}
