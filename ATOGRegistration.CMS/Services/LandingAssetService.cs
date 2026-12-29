using System.Text.Json;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Hosting;
using ATOGRegistration.Application.Interfaces;
using ATOGRegistration.CMS.Data;
using ATOGRegistration.CMS.Interfaces;
using ATOGRegistration.CMS.Models;

namespace ATOGRegistration.CMS.Services
{
    public sealed class LandingAssetService : ILandingAssetService
    {
        private readonly CmsDbContext _db;
        private readonly IFileSecurityScanner _scanner;
        private readonly IConfiguration _configuration;
        private readonly IHostEnvironment _environment;
        private static readonly string[] AllowedExtensions = { ".pdf", ".doc", ".docx", ".xls", ".xlsx", ".jpg", ".jpeg", ".png", ".gif", ".bmp", ".webp" };
        public const string RelativeDirectory = "uploads/CMSdocuments/";

        public LandingAssetService(CmsDbContext db, IFileSecurityScanner scanner, IConfiguration configuration, IHostEnvironment environment)
        {
            _db = db;
            _scanner = scanner;
            _configuration = configuration;
            _environment = environment;
        }

        public async Task<LandingAssetUploadDto> UploadDraftAsync(string sectionKey, IFormFile file, string actor, CancellationToken cancellationToken)
        {
            if (file == null || file.Length == 0) throw new ArgumentException("The file is empty.");
            if (file.Length > 10 * 1024 * 1024) throw new ArgumentException("The file exceeds the 10 MB limit.");
            var extension = Path.GetExtension(file.FileName).ToLowerInvariant();
            if (!AllowedExtensions.Contains(extension)) throw new ArgumentException("This file type is not allowed.");

            byte[] content;
            await using (var stream = file.OpenReadStream())
            using (var buffer = new MemoryStream((int)file.Length))
            {
                await stream.CopyToAsync(buffer, cancellationToken);
                content = buffer.ToArray();
            }
            var scan = await _scanner.ScanAsync(content, file.FileName, cancellationToken);
            if (!scan.IsSafe) throw new ArgumentException(scan.Reason ?? "The file was rejected by security checks.");

            var section = await _db.LandingSections.SingleOrDefaultAsync(x => x.Key == sectionKey, cancellationToken)
                ?? throw new KeyNotFoundException("Section not found.");
            var revision = await _db.LandingSectionRevisions.SingleAsync(x => x.Id == section.DraftRevisionId && x.SectionId == section.Id, cancellationToken);

            var root = ResolveStorageRoot();
            Directory.CreateDirectory(root);
            var key = Guid.NewGuid().ToString("N");
            var relativePath = RelativeDirectory + key + extension;
            var privatePath = Path.Combine(root, key + extension);
            await File.WriteAllBytesAsync(privatePath, content, cancellationToken);

            var asset = new LandingAsset
            {
                Key = key,
                OriginalFileName = Path.GetFileName(file.FileName),
                ContentType = string.IsNullOrWhiteSpace(file.ContentType) ? "application/octet-stream" : file.ContentType,
                Length = file.Length,
                PrivatePath = relativePath,
                CreatedAt = DateTime.UtcNow,
                CreatedBy = actor
            };
            _db.LandingAssets.Add(asset);
            await _db.SaveChangesAsync(cancellationToken);
            _db.LandingRevisionAssets.Add(new LandingRevisionAsset { SectionRevisionId = revision.Id, AssetId = asset.Id });
            await _db.SaveChangesAsync(cancellationToken);

            return new LandingAssetUploadDto(asset.Key, asset.OriginalFileName, asset.ContentType, asset.Length, $"/api/landing-assets/{asset.Key}");
        }

        public async Task PromoteDraftAsync(string sectionKey, CancellationToken cancellationToken)
        {
            var section = await _db.LandingSections.SingleOrDefaultAsync(x => x.Key == sectionKey, cancellationToken)
                ?? throw new KeyNotFoundException("Section not found.");
            var revisionId = section.DraftRevisionId ?? throw new ArgumentException("Save a draft before publishing.");
            var revision = await _db.LandingSectionRevisions.AsNoTracking().SingleAsync(x => x.Id == revisionId && x.SectionId == section.Id, cancellationToken);
            var keys = ReferencedAssetKeys(revision.ContentJson);
            if (keys.Count == 0) return;
            var assets = await _db.LandingAssets.Where(x => keys.Contains(x.Key) &&
                x.Revisions.Any(link => link.SectionRevisionId == revisionId)).ToListAsync(cancellationToken);
            if (assets.Count != keys.Count) throw new InvalidOperationException("A referenced resource file is missing from this draft.");

            foreach (var asset in assets)
            {
                if (!string.IsNullOrEmpty(asset.PublishedPath) && File.Exists(ResolvePath(asset.PublishedPath, asset.Key))) continue;
                var source = ResolvePath(asset.PrivatePath, asset.Key);
                if (!File.Exists(source)) throw new InvalidOperationException("A staged file is missing and cannot be published.");
                if (Path.IsPathRooted(asset.PrivatePath))
                    throw new InvalidOperationException("A legacy resource file must be migrated before publication.");
                asset.PublishedPath = asset.PrivatePath;
            }
            await _db.SaveChangesAsync(cancellationToken);
        }

        // Access is restricted to an asset linked to this section's current draft, including a freshly staged upload.
        private async Task<LandingAsset?> FindDraftAssetAsync(string sectionKey, string assetKey, CancellationToken cancellationToken)
        {
            if (!LandingSectionValidation.IsKey(sectionKey) || !LandingSectionValidation.IsKey(assetKey)) return null;
            return await _db.LandingAssets.AsNoTracking().SingleOrDefaultAsync(asset => asset.Key == assetKey &&
                asset.Revisions.Any(link => link.SectionRevision.Section.Key == sectionKey &&
                    link.SectionRevision.Section.DraftRevisionId == link.SectionRevisionId), cancellationToken);
        }

        private static string? PreviewMediaType(string path) => Path.GetExtension(path).ToLowerInvariant() switch
        {
            ".pdf" => "application/pdf",
            ".jpg" or ".jpeg" => "image/jpeg",
            ".png" => "image/png",
            ".gif" => "image/gif",
            ".bmp" => "image/bmp",
            ".webp" => "image/webp",
            _ => null
        };

        public async Task<LandingAssetInfoDto?> GetDraftInfoAsync(string sectionKey, string assetKey, CancellationToken cancellationToken)
        {
            var asset = await FindDraftAssetAsync(sectionKey, assetKey, cancellationToken);
            if (asset == null || !File.Exists(ResolvePath(asset.PrivatePath, asset.Key))) return null;
            return new LandingAssetInfoDto(asset.Key, asset.OriginalFileName, asset.Length, PreviewMediaType(asset.PrivatePath) != null);
        }

        public async Task<(string FileName, string ContentType, byte[] Content)?> GetDraftFileAsync(string sectionKey, string assetKey, CancellationToken cancellationToken)
        {
            var asset = await FindDraftAssetAsync(sectionKey, assetKey, cancellationToken);
            if (asset == null) return null;
            var path = ResolvePath(asset.PrivatePath, asset.Key);
            if (!File.Exists(path)) return null;
            return (asset.OriginalFileName, PreviewMediaType(asset.PrivatePath) ?? "application/octet-stream",
                await File.ReadAllBytesAsync(path, cancellationToken));
        }

        public async Task<(string FileName, string ContentType, byte[] Content)?> GetPublishedAsync(string assetKey, CancellationToken cancellationToken)
        {
            if (!Guid.TryParseExact(assetKey, "N", out _)) return null;
            var asset = await _db.LandingAssets.AsNoTracking().SingleOrDefaultAsync(x => x.Key == assetKey, cancellationToken);
            if (asset?.PublishedPath == null) return null;
            var path = ResolvePath(asset.PublishedPath, asset.Key);
            if (!File.Exists(path)) return null;

            var publishedContent = await _db.LandingRevisionAssets.AsNoTracking().Where(link =>
                link.AssetId == asset.Id && link.SectionRevision.Section.PublishedRevisionId == link.SectionRevisionId)
                .Select(link => link.SectionRevision.ContentJson).ToListAsync(cancellationToken);
            if (!publishedContent.Any(content => ReferencedAssetKeys(content).Contains(assetKey))) return null;
            return (asset.OriginalFileName, "application/octet-stream", await File.ReadAllBytesAsync(path, cancellationToken));
        }

        private static HashSet<string> ReferencedAssetKeys(string contentJson)
        {
            var content = JsonSerializer.Deserialize<LandingContent>(contentJson)
                ?? throw new InvalidOperationException("The section content could not be read.");
            return content.Items.Where(item => item.AssetKey != null).Select(item => item.AssetKey!).ToHashSet(StringComparer.Ordinal);
        }

        private string ResolveStorageRoot()
        {
            var configured = _configuration["LandingCms:UploadRoot"];
            return string.IsNullOrWhiteSpace(configured)
                ? Path.Combine(_environment.ContentRootPath, "wwwroot", "uploads", "CMSdocuments")
                : Path.GetFullPath(configured, _environment.ContentRootPath);
        }

        private string ResolvePath(string storedPath, string key)
        {
            var extension = Path.GetExtension(storedPath).ToLowerInvariant();
            if (!LandingSectionValidation.IsKey(key) || !AllowedExtensions.Contains(extension))
                throw new InvalidOperationException("A resource file path is invalid.");
            if (Path.IsPathFullyQualified(storedPath))
            {
                if (!string.Equals(Path.GetFileName(storedPath), key + extension, StringComparison.OrdinalIgnoreCase))
                    throw new InvalidOperationException("A legacy resource file path is invalid.");
                return storedPath;
            }
            var expected = RelativeDirectory + key + extension;
            if (!string.Equals(storedPath, expected, StringComparison.Ordinal))
                throw new InvalidOperationException("A resource file path is invalid.");
            return Path.Combine(ResolveStorageRoot(), key + extension);
        }
    }
}
