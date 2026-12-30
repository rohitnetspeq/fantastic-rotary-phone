using System.Data;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using ATOGRegistration.CMS.Data;
using ATOGRegistration.CMS.Interfaces;
using ATOGRegistration.CMS.Models;

namespace ATOGRegistration.CMS.Services
{
    public sealed class LandingSectionService : ILandingSectionService
    {
        private readonly CmsDbContext _db;
        private readonly ILandingAssetService? _assets;
        public LandingSectionService(CmsDbContext db, ILandingAssetService? assets = null)
        {
            _db = db;
            _assets = assets;
        }

        public async Task<IReadOnlyList<LandingSectionDto>> GetAllAsync(string actor, CancellationToken cancellationToken)
        {
            ValidateActor(actor);
            await EnsureRequiredSectionAsync(actor, cancellationToken);
            var sections = await _db.LandingSections.AsNoTracking().OrderBy(x => x.PublishedOrder ?? int.MaxValue)
                .ThenBy(x => x.Id).ToListAsync(cancellationToken);
            var draftIds = sections.Where(x => x.DraftRevisionId.HasValue).Select(x => x.DraftRevisionId!.Value).ToArray();
            var drafts = await _db.LandingSectionRevisions.AsNoTracking().Include(x => x.DetailPages)
                .Where(x => draftIds.Contains(x.Id)).ToListAsync(cancellationToken);
            return sections.Select(x => ToDraft(x, drafts.Single(r => r.Id == x.DraftRevisionId && r.SectionId == x.Id))).ToList();
        }

        public async Task<LandingSectionDto?> GetDraftAsync(string key, CancellationToken cancellationToken)
        {
            ValidateKey(key);
            var section = await _db.LandingSections.AsNoTracking().SingleOrDefaultAsync(x => x.Key == key, cancellationToken);
            if (section == null) return null;
            var revision = await _db.LandingSectionRevisions.AsNoTracking().Include(x => x.DetailPages)
                .SingleAsync(x => x.Id == section.DraftRevisionId && x.SectionId == section.Id, cancellationToken);
            return ToDraft(section, revision);
        }

        public async Task<LandingSectionDto> CreateAsync(SaveLandingSectionRequest request, string actor, CancellationToken cancellationToken)
        {
            ValidateActor(actor);
            LandingSectionValidation.ValidateAndSanitize(request, false);
            await using var tx = await _db.Database.BeginTransactionAsync(IsolationLevel.Serializable, cancellationToken);
            var section = new LandingSection { Key = Guid.NewGuid().ToString("N"), UpdatedBy = actor, UpdatedAt = DateTime.UtcNow };
            _db.LandingSections.Add(section);
            await _db.SaveChangesAsync(cancellationToken);
            var revision = NewRevision(section.Id, request, actor);
            _db.LandingSectionRevisions.Add(revision);
            await _db.SaveChangesAsync(cancellationToken);
            await AssociateAssetsAsync(revision, request, cancellationToken);
            section.DraftRevisionId = revision.Id;
            await _db.SaveChangesAsync(cancellationToken);
            await tx.CommitAsync(cancellationToken);
            return ToDraft(section, revision);
        }

        public async Task<LandingSectionDto> SaveAsync(string key, SaveLandingSectionRequest request, string actor, CancellationToken cancellationToken)
        {
            ValidateKey(key);
            ValidateActor(actor);
            LandingSectionValidation.ValidateAndSanitize(request, false);
            var version = ParseVersion(request.Version);
            await using var tx = await _db.Database.BeginTransactionAsync(IsolationLevel.Serializable, cancellationToken);
            var section = await _db.LandingSections.SingleOrDefaultAsync(x => x.Key == key, cancellationToken)
                ?? throw new KeyNotFoundException("Section not found.");
            CheckVersion(section, version);
            var revision = NewRevision(section.Id, request, actor);
            _db.LandingSectionRevisions.Add(revision);
            await _db.SaveChangesAsync(cancellationToken);
            await AssociateAssetsAsync(revision, request, cancellationToken);
            section.DraftRevisionId = revision.Id;
            section.UpdatedAt = DateTime.UtcNow;
            section.UpdatedBy = actor;
            _db.Entry(section).Property(x => x.RowVersion).OriginalValue = version;
            await _db.SaveChangesAsync(cancellationToken);
            await tx.CommitAsync(cancellationToken);
            return ToDraft(section, revision);
        }

        public async Task PublishAsync(string key, string version, string actor, CancellationToken cancellationToken)
        {
            ValidateKey(key);
            ValidateActor(actor);
            var expected = ParseVersion(version);
            await using var tx = await _db.Database.BeginTransactionAsync(IsolationLevel.Serializable, cancellationToken);
            var sections = await _db.LandingSections.OrderBy(x => x.Id).ToListAsync(cancellationToken);
            var section = sections.SingleOrDefault(x => x.Key == key) ?? throw new KeyNotFoundException("Section not found.");
            CheckVersion(section, expected);
            var revision = await _db.LandingSectionRevisions.Include(x => x.DetailPages)
                .SingleAsync(x => x.Id == section.DraftRevisionId && x.SectionId == section.Id, cancellationToken);
            var draft = ToRequest(revision);
            LandingSectionValidation.ValidateAndSanitize(draft, true);
            if (draft.Content.Items.Any(x => x.AssetKey != null))
            {
                if (_assets == null) throw new InvalidOperationException("Landing asset storage is unavailable.");
                await _assets.PromoteDraftAsync(key, cancellationToken);
            }
            var ordered = sections.Where(x => x.PublishedRevisionId != null && x.Id != section.Id)
                .OrderBy(x => x.PublishedOrder).ThenBy(x => x.Id).ToList();
            ordered.Insert(Math.Min(draft.DesiredOrder, ordered.Count), section);
            for (var index = 0; index < ordered.Count; index++) ordered[index].PublishedOrder = index;
            section.PublishedRevisionId = revision.Id;
            section.PublishedAt = DateTime.UtcNow;
            section.PublishedBy = actor;
            _db.Entry(section).Property(x => x.RowVersion).OriginalValue = expected;
            await _db.SaveChangesAsync(cancellationToken);
            await tx.CommitAsync(cancellationToken);
        }

        public async Task DeleteAsync(string key, string version, CancellationToken cancellationToken)
        {
            ValidateKey(key);
            var expected = ParseVersion(version);
            await using var tx = await _db.Database.BeginTransactionAsync(IsolationLevel.Serializable, cancellationToken);
            var section = await _db.LandingSections.SingleOrDefaultAsync(x => x.Key == key, cancellationToken)
                ?? throw new KeyNotFoundException("Section not found.");
            if (section.IsRequired) throw new ArgumentException("The required Service Details section cannot be deleted.");
            CheckVersion(section, expected);
            _db.Entry(section).Property(x => x.RowVersion).OriginalValue = expected;
            section.DraftRevisionId = null;
            section.PublishedRevisionId = null;
            await _db.SaveChangesAsync(cancellationToken);
            _db.LandingSections.Remove(section);
            await _db.SaveChangesAsync(cancellationToken);
            await tx.CommitAsync(cancellationToken);
        }

        public async Task<IReadOnlyList<PublishedLandingSectionDto>> GetPublishedAsync(CancellationToken cancellationToken)
        {
            var revisions = await _db.LandingSectionRevisions.AsNoTracking()
                .Include(x => x.Section).Include(x => x.DetailPages).AsSingleQuery()
                .Where(x => x.Section.PublishedRevisionId == x.Id)
                .OrderBy(x => x.Section.PublishedOrder).ThenBy(x => x.SectionId)
                .ToListAsync(cancellationToken);
            return revisions.Select(revision =>
            {
                var section = revision.Section;
                var request = ToRequest(revision);
                return new PublishedLandingSectionDto(section.Key, section.PublishedOrder!.Value, revision.Title,
                    revision.Subtitle, revision.Eyebrow, revision.Layout, request.Content, revision.ShowInNavigation,
                    revision.NavigationLabel, request.DetailPages);
            }).ToList();
        }

        private async Task EnsureRequiredSectionAsync(string actor, CancellationToken cancellationToken)
        {
            await using var tx = await _db.Database.BeginTransactionAsync(IsolationLevel.Serializable, cancellationToken);
            if (!await _db.LandingSections.AnyAsync(x => x.IsRequired, cancellationToken))
            {
                var section = new LandingSection { Key = Guid.NewGuid().ToString("N"), IsRequired = true, UpdatedAt = DateTime.UtcNow, UpdatedBy = actor };
                _db.LandingSections.Add(section);
                await _db.SaveChangesAsync(cancellationToken);
                var revision = NewRevision(section.Id, new SaveLandingSectionRequest
                {
                    Title = "Official Guidelines & Requirements", Eyebrow = "Service Details", Layout = LandingLayouts.Cards
                }, actor);
                _db.LandingSectionRevisions.Add(revision);
                await _db.SaveChangesAsync(cancellationToken);
                section.DraftRevisionId = revision.Id;
                await _db.SaveChangesAsync(cancellationToken);
            }
            await tx.CommitAsync(cancellationToken);
        }

        private async Task AssociateAssetsAsync(LandingSectionRevision revision, SaveLandingSectionRequest request, CancellationToken cancellationToken)
        {
            var keys = request.Content.Items.Where(x => x.AssetKey != null).Select(x => x.AssetKey!).Distinct().ToArray();
            if (keys.Length == 0) return;
            var assets = await _db.LandingAssets.Where(x => keys.Contains(x.Key) &&
                x.Revisions.Any(link => link.SectionRevision.SectionId == revision.SectionId)).ToListAsync(cancellationToken);
            var missing = keys.Except(assets.Select(x => x.Key), StringComparer.Ordinal).ToArray();
            if (missing.Length > 0) throw new ArgumentException("One or more uploaded resource files do not belong to this section.");
            foreach (var asset in assets)
                _db.LandingRevisionAssets.Add(new LandingRevisionAsset { SectionRevisionId = revision.Id, AssetId = asset.Id });
            await _db.SaveChangesAsync(cancellationToken);
        }

        private static LandingSectionRevision NewRevision(long sectionId, SaveLandingSectionRequest request, string actor) => new()
        {
            SectionId = sectionId, Title = request.Title, Subtitle = request.Subtitle, Eyebrow = request.Eyebrow,
            Layout = request.Layout, ContentVersion = LandingSectionValidation.CurrentContentVersion,
            ContentJson = JsonSerializer.Serialize(request.Content), ShowInNavigation = request.ShowInNavigation,
            NavigationLabel = request.NavigationLabel, DesiredOrder = request.DesiredOrder,
            CreatedBy = actor, CreatedAt = DateTime.UtcNow,
            DetailPages = request.DetailPages.Select(x => new LandingDetailPageRevision { Key = x.Key, Title = x.Title, Html = x.Html }).ToList()
        };

        private static SaveLandingSectionRequest ToRequest(LandingSectionRevision revision)
        {
            if (revision.ContentVersion != LandingSectionValidation.CurrentContentVersion)
                throw new InvalidOperationException("Unsupported landing section content version.");
            return new SaveLandingSectionRequest
            {
                Title = revision.Title, Subtitle = revision.Subtitle, Eyebrow = revision.Eyebrow, Layout = revision.Layout,
                Content = JsonSerializer.Deserialize<LandingContent>(revision.ContentJson) ?? throw new InvalidOperationException("Invalid landing section content."),
                ShowInNavigation = revision.ShowInNavigation, NavigationLabel = revision.NavigationLabel, DesiredOrder = revision.DesiredOrder,
                DetailPages = revision.DetailPages.Select(x => new LandingDetailPageInput { Key = x.Key, Title = x.Title, Html = x.Html }).ToList()
            };
        }

        private static LandingSectionDto ToDraft(LandingSection section, LandingSectionRevision revision) =>
            new(section.Key, section.IsRequired, section.PublishedRevisionId != null, section.PublishedOrder,
                section.UpdatedAt, section.PublishedAt, Convert.ToBase64String(section.RowVersion), ToRequest(revision));

        private static void CheckVersion(LandingSection section, byte[] version)
        {
            if (!section.RowVersion.SequenceEqual(version)) throw new DbUpdateConcurrencyException("This section changed. Reload it before continuing.");
        }

        private static byte[] ParseVersion(string? value)
        {
            try
            {
                var bytes = Convert.FromBase64String(value ?? string.Empty);
                if (bytes.Length == 8) return bytes;
            }
            catch (FormatException) { }
            throw new ArgumentException("The section version is invalid. Reload the section.");
        }

        private static void ValidateKey(string key)
        {
            if (!LandingSectionValidation.IsKey(key)) throw new ArgumentException("Invalid section key.");
        }

        private static void ValidateActor(string actor)
        {
            if (string.IsNullOrWhiteSpace(actor) || actor.Length > 450) throw new ArgumentException("A valid editor identity is required.");
        }
    }
}
