using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Hosting;
using ATOGRegistration.Api.Middlewares;
using ATOGRegistration.Application.DTOs;
using ATOGRegistration.Application.Interfaces;
using ATOGRegistration.CMS.Data;
using ATOGRegistration.CMS.Interfaces;
using ATOGRegistration.CMS.Models;
using ATOGRegistration.CMS.Services;

namespace ATOGRegistration.Infrastructure.Tests
{
    public class LandingSectionServiceTests
    {
        [Fact]
        public async Task Required_section_is_created_once_and_cannot_be_deleted()
        {
            await using var db = CreateContext();
            var service = new LandingSectionService(db);
            var initial = Assert.Single(await service.GetAllAsync("editor", default));
            Assert.True(initial.IsRequired);
            Assert.False(initial.IsPublished);
            Assert.Equal("Service Details", initial.Draft.Eyebrow);
            Assert.Single(await service.GetAllAsync("editor", default));
            var entity = await db.LandingSections.SingleAsync();
            entity.RowVersion = new byte[8];
            await db.SaveChangesAsync();
            await Assert.ThrowsAsync<ArgumentException>(() => service.DeleteAsync(initial.Key, Convert.ToBase64String(new byte[8]), default));
            Assert.Empty(await service.GetPublishedAsync(default));
        }

        [Fact]
        public async Task Publishing_uses_saved_draft_and_later_edits_remain_private()
        {
            await using var db = CreateContext();
            var service = new LandingSectionService(db);
            var original = await service.CreateAsync(Draft("Original"), "editor", default);
            var entity = await db.LandingSections.SingleAsync(x => x.Key == original.Key);
            entity.RowVersion = new byte[8];
            await db.SaveChangesAsync();
            var version = Convert.ToBase64String(entity.RowVersion);
            await service.PublishAsync(original.Key, version, "editor", default);
            Assert.Equal("Original", Assert.Single(await service.GetPublishedAsync(default)).Title);
            var changed = Draft("Unpublished edit");
            changed.Version = version;
            await service.SaveAsync(original.Key, changed, "editor", default);
            Assert.Equal("Unpublished edit", (await service.GetDraftAsync(original.Key, default))!.Draft.Title);
            Assert.Equal("Original", Assert.Single(await service.GetPublishedAsync(default)).Title);
        }

        [Fact]
        public async Task Card_appearance_and_inline_icons_round_trip_with_draft_and_publication()
        {
            await using var db = CreateContext();
            var service = new LandingSectionService(db);
            var pageKey = Guid.NewGuid().ToString("N");
            var request = Draft("Contacts");
            var item = request.Content.Items[0];
            item.Icon = "building";
            item.PillLabel = "District";
            item.FooterText = "Contact our office";
            item.Html = "<p><i class=\"fa-solid fa-phone\"></i> Call us</p>";
            item.DetailPageKey = pageKey;
            request.DetailPages.Add(new LandingDetailPageInput { Key = pageKey, Title = "Details", Html = "<p><i class=\"fa-solid fa-envelope\"></i> Email us</p>" });
            var created = await service.CreateAsync(request, "editor", default);
            var entity = await db.LandingSections.SingleAsync(x => x.Key == created.Key);
            entity.RowVersion = new byte[8];
            await db.SaveChangesAsync();
            var draft = (await service.GetDraftAsync(created.Key, default))!.Draft;
            Assert.Equal("building", draft.Content.Items[0].Icon);
            Assert.Equal("District", draft.Content.Items[0].PillLabel);
            Assert.Equal("Contact our office", draft.Content.Items[0].FooterText);
            Assert.Contains("fa-phone", draft.Content.Items[0].Html);
            Assert.Contains("fa-envelope", draft.DetailPages[0].Html);
            await service.PublishAsync(created.Key, Convert.ToBase64String(new byte[8]), "editor", default);
            var published = Assert.Single(await service.GetPublishedAsync(default));
            Assert.Equal("building", published.Content.Items[0].Icon);
            Assert.Equal("District", published.Content.Items[0].PillLabel);
            Assert.Equal("Contact our office", published.Content.Items[0].FooterText);
            Assert.Contains("fa-phone", published.Content.Items[0].Html);
            Assert.Contains("fa-envelope", Assert.Single(published.DetailPages).Html);
        }

        [Fact]
        public async Task Publishing_reorders_only_the_published_sections()
        {
            await using var db = CreateContext();
            var service = new LandingSectionService(db);
            var first = await service.CreateAsync(Draft("First"), "editor", default);
            var secondRequest = Draft("Second");
            secondRequest.DesiredOrder = 0;
            var second = await service.CreateAsync(secondRequest, "editor", default);
            foreach (var section in await db.LandingSections.ToListAsync()) section.RowVersion = new byte[8];
            await db.SaveChangesAsync();
            var version = Convert.ToBase64String(new byte[8]);
            await service.PublishAsync(first.Key, version, "editor", default);
            await service.PublishAsync(second.Key, version, "editor", default);
            var published = await service.GetPublishedAsync(default);
            Assert.Equal(new[] { "Second", "First" }, published.Select(x => x.Title));
            Assert.Equal(new[] { 0, 1 }, published.Select(x => x.Order));
        }

        [Fact]
        public async Task Stale_version_and_asset_references_are_rejected()
        {
            await using var db = CreateContext();
            var service = new LandingSectionService(db);
            var created = await service.CreateAsync(Draft("First"), "editor", default);
            var entity = await db.LandingSections.SingleAsync();
            entity.RowVersion = new byte[] { 1, 0, 0, 0, 0, 0, 0, 0 };
            await db.SaveChangesAsync();
            await Assert.ThrowsAsync<DbUpdateConcurrencyException>(() => service.PublishAsync(created.Key, Convert.ToBase64String(new byte[8]), "editor", default));
            var resource = Draft("Resource");
            resource.Layout = LandingLayouts.Resources;
            resource.Content.Items[0].AssetKey = Guid.NewGuid().ToString("N");
            await Assert.ThrowsAsync<ArgumentException>(() => service.CreateAsync(resource, "editor", default));
            Assert.Empty(await service.GetPublishedAsync(default));
        }

        [Fact]
        public async Task Files_must_belong_to_the_section_and_promotion_follows_version_validation()
        {
            await using var db = CreateContext();
            var assets = new RecordingAssetService();
            var service = new LandingSectionService(db, assets);
            var owner = await service.CreateAsync(Draft("Owner"), "editor", default);
            var other = await service.CreateAsync(Draft("Other"), "editor", default);
            var ownerEntity = await db.LandingSections.SingleAsync(x => x.Key == owner.Key);
            var otherEntity = await db.LandingSections.SingleAsync(x => x.Key == other.Key);
            ownerEntity.RowVersion = otherEntity.RowVersion = new byte[8];
            var asset = new LandingAsset { Key = Guid.NewGuid().ToString("N") };
            db.LandingAssets.Add(asset);
            await db.SaveChangesAsync();
            db.LandingRevisionAssets.Add(new LandingRevisionAsset { SectionRevisionId = ownerEntity.DraftRevisionId!.Value, AssetId = asset.Id });
            await db.SaveChangesAsync();
            var version = Convert.ToBase64String(new byte[8]);
            var request = Draft("Resource");
            request.Layout = LandingLayouts.Resources;
            request.Content.Items[0].AssetKey = asset.Key;
            request.Version = version;
            await Assert.ThrowsAsync<ArgumentException>(() => service.SaveAsync(other.Key, request, "editor", default));
            await service.SaveAsync(owner.Key, request, "editor", default);
            await Assert.ThrowsAsync<DbUpdateConcurrencyException>(() => service.PublishAsync(owner.Key, Convert.ToBase64String(new byte[] { 1, 0, 0, 0, 0, 0, 0, 0 }), "editor", default));
            Assert.Empty(assets.Promoted);
            await service.PublishAsync(owner.Key, version, "editor", default);
            Assert.Equal(new[] { owner.Key }, assets.Promoted);
        }

        [Fact]
        public async Task Only_files_referenced_by_a_published_revision_are_promoted_and_downloadable()
        {
            await using var db = CreateContext();
            var sections = new LandingSectionService(db);
            var created = await sections.CreateAsync(Draft("Resources"), "editor", default);
            var section = await db.LandingSections.SingleAsync(x => x.Key == created.Key);
            var revision = await db.LandingSectionRevisions.SingleAsync(x => x.Id == section.DraftRevisionId);
            var root = Path.Combine(Path.GetTempPath(), "landing-cms-test-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(root);
            var referenced = new LandingAsset { Key = Guid.NewGuid().ToString("N"), OriginalFileName = "one.pdf" };
            var unreferenced = new LandingAsset { Key = Guid.NewGuid().ToString("N"), OriginalFileName = "two.pdf" };
            referenced.PrivatePath = LandingAssetService.RelativeDirectory + referenced.Key + ".pdf";
            unreferenced.PrivatePath = LandingAssetService.RelativeDirectory + unreferenced.Key + ".pdf";
            var privateFile = Path.Combine(root, referenced.Key + ".pdf");
            var otherFile = Path.Combine(root, unreferenced.Key + ".pdf");
            await File.WriteAllTextAsync(privateFile, "referenced");
            await File.WriteAllTextAsync(otherFile, "unreferenced");
            try
            {
                db.LandingAssets.AddRange(referenced, unreferenced);
                await db.SaveChangesAsync();
                db.LandingRevisionAssets.AddRange(new LandingRevisionAsset { SectionRevisionId = revision.Id, AssetId = referenced.Id },
                    new LandingRevisionAsset { SectionRevisionId = revision.Id, AssetId = unreferenced.Id });
                revision.ContentJson = System.Text.Json.JsonSerializer.Serialize(new LandingContent { Items = new() { new() { Title = "File", AssetKey = referenced.Key } } });
                await db.SaveChangesAsync();
                var config = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?> { ["LandingCms:UploadRoot"] = root }).Build();
                var service = new LandingAssetService(db, new UnusedScanner(), config, new TestEnvironment { ContentRootPath = root });
                var draftInfo = await service.GetDraftInfoAsync(section.Key, referenced.Key, default);
                Assert.NotNull(draftInfo);
                Assert.Equal("one.pdf", draftInfo!.FileName);
                Assert.True(draftInfo.CanPreview);
                var draftFile = await service.GetDraftFileAsync(section.Key, referenced.Key, default);
                Assert.NotNull(draftFile);
                Assert.Equal("application/pdf", draftFile!.Value.ContentType);
                Assert.Equal("referenced", System.Text.Encoding.UTF8.GetString(draftFile.Value.Content));
                var otherSection = await sections.CreateAsync(Draft("Other"), "editor", default);
                Assert.Null(await service.GetDraftInfoAsync(otherSection.Key, referenced.Key, default));
                Assert.Null(await service.GetDraftFileAsync(otherSection.Key, referenced.Key, default));
                Assert.Null(await service.GetPublishedAsync(referenced.Key, default));

                await service.PromoteDraftAsync(section.Key, default);
                Assert.Equal(referenced.PrivatePath, referenced.PublishedPath);
                Assert.Null(unreferenced.PublishedPath);
                Assert.Null(await service.GetPublishedAsync(referenced.Key, default));
                section.PublishedRevisionId = revision.Id;
                unreferenced.PublishedPath = unreferenced.PrivatePath;
                await db.SaveChangesAsync();
                Assert.NotNull(await service.GetPublishedAsync(referenced.Key, default));
                Assert.Null(await service.GetPublishedAsync(unreferenced.Key, default));
            }
            finally
            {
                File.Delete(privateFile);
                File.Delete(otherFile);
                Directory.Delete(root);
            }
        }

        [Fact]
        public async Task Direct_document_requests_are_blocked_but_api_routes_are_not()
        {
            var called = false;
            var middleware = new BlockLandingDocumentsMiddleware(_ => { called = true; return Task.CompletedTask; });
            var context = new DefaultHttpContext();
            context.Request.Path = "/Uploads/CMSdocuments/file.pdf";
            await middleware.InvokeAsync(context);
            Assert.Equal(404, context.Response.StatusCode);
            Assert.False(called);
            context.Request.Path = "/api/landing-assets/file";
            await middleware.InvokeAsync(context);
            Assert.True(called);
        }

        [Fact]
        public async Task Upload_stores_relative_path_and_published_file_can_be_resolved_after_relocation()
        {
            await using var db = CreateContext();
            var sections = new LandingSectionService(db);
            var created = await sections.CreateAsync(Draft("Resources"), "editor", default);
            var section = await db.LandingSections.SingleAsync(x => x.Key == created.Key);
            var revision = await db.LandingSectionRevisions.SingleAsync(x => x.Id == section.DraftRevisionId);
            var root = Path.Combine(Path.GetTempPath(), "landing-upload-test-" + Guid.NewGuid().ToString("N"));
            var relocated = root + "-relocated";
            Directory.CreateDirectory(root);
            Directory.CreateDirectory(relocated);
            string? firstFile = null, secondFile = null;
            try
            {
                var config = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?> { ["LandingCms:UploadRoot"] = root }).Build();
                var environment = new TestEnvironment { ContentRootPath = root };
                var service = new LandingAssetService(db, new SafeScanner(), config, environment);
                using var stream = new MemoryStream(new byte[] { 1, 2, 3 });
                var file = new FormFile(stream, 0, stream.Length, "file", "notice.pdf") { Headers = new HeaderDictionary(), ContentType = "application/pdf" };
                var uploaded = await service.UploadDraftAsync(created.Key, file, "editor", default);
                var asset = await db.LandingAssets.SingleAsync();
                Assert.Equal(LandingAssetService.RelativeDirectory + uploaded.Key + ".pdf", asset.PrivatePath);
                Assert.False(Path.IsPathRooted(asset.PrivatePath));
                Assert.Null(asset.PublishedPath);
                firstFile = Path.Combine(root, uploaded.Key + ".pdf");
                Assert.True(File.Exists(firstFile));
                revision.ContentJson = System.Text.Json.JsonSerializer.Serialize(new LandingContent { Items = new() { new() { Title = "Notice", AssetKey = uploaded.Key } } });
                await db.SaveChangesAsync();
                await service.PromoteDraftAsync(created.Key, default);
                Assert.Null(await service.GetPublishedAsync(uploaded.Key, default));
                section.PublishedRevisionId = revision.Id;
                await db.SaveChangesAsync();
                Assert.Equal(new byte[] { 1, 2, 3 }, (await service.GetPublishedAsync(uploaded.Key, default))!.Value.Content);
                secondFile = Path.Combine(relocated, uploaded.Key + ".pdf");
                File.Copy(firstFile, secondFile);
                config["LandingCms:UploadRoot"] = relocated;
                Assert.Equal(new byte[] { 1, 2, 3 }, (await service.GetPublishedAsync(uploaded.Key, default))!.Value.Content);
            }
            finally
            {
                if (firstFile != null) File.Delete(firstFile);
                if (secondFile != null) File.Delete(secondFile);
                Directory.Delete(root);
                Directory.Delete(relocated);
            }
        }

        private sealed class SafeScanner : IFileSecurityScanner
        {
            public Task<FileScanResultDto> ScanAsync(byte[] content, string fileName, CancellationToken cancellationToken = default) =>
                Task.FromResult(FileScanResultDto.Safe("test", "pdf"));
        }

        private sealed class TestEnvironment : IHostEnvironment
        {
            public string EnvironmentName { get; set; } = "Test";
            public string ApplicationName { get; set; } = "Tests";
            public string ContentRootPath { get; set; } = string.Empty;
            public IFileProvider ContentRootFileProvider { get; set; } = new NullFileProvider();
        }

        private sealed class UnusedScanner : IFileSecurityScanner
        {
            public Task<FileScanResultDto> ScanAsync(byte[] content, string fileName, CancellationToken cancellationToken = default) => throw new NotSupportedException();
        }

        private sealed class RecordingAssetService : ILandingAssetService
        {
            public List<string> Promoted { get; } = new();
            public Task PromoteDraftAsync(string key, CancellationToken cancellationToken) { Promoted.Add(key); return Task.CompletedTask; }
            public Task<LandingAssetUploadDto> UploadDraftAsync(string key, IFormFile file, string actor, CancellationToken cancellationToken) => throw new NotSupportedException();
            public Task<LandingAssetInfoDto?> GetDraftInfoAsync(string sectionKey, string assetKey, CancellationToken cancellationToken) => throw new NotSupportedException();
            public Task<(string FileName, string ContentType, byte[] Content)?> GetDraftFileAsync(string sectionKey, string assetKey, CancellationToken cancellationToken) => throw new NotSupportedException();
            public Task<(string FileName, string ContentType, byte[] Content)?> GetPublishedAsync(string key, CancellationToken cancellationToken) => throw new NotSupportedException();
        }

        private static SaveLandingSectionRequest Draft(string title) => new()
        {
            Title = title, Layout = LandingLayouts.Cards,
            Content = new LandingContent { Items = new() { new() { Title = "Item" } } }
        };

        private static CmsDbContext CreateContext() => new InMemoryCmsDbContext(new DbContextOptionsBuilder<CmsDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .ConfigureWarnings(x => x.Ignore(InMemoryEventId.TransactionIgnoredWarning)).Options);

        private sealed class InMemoryCmsDbContext : CmsDbContext
        {
            public InMemoryCmsDbContext(DbContextOptions<CmsDbContext> options) : base(options) { }

            protected override void OnModelCreating(ModelBuilder builder)
            {
                base.OnModelCreating(builder);
                var section = builder.Entity<LandingSection>().Metadata;
                foreach (var foreignKey in section.GetForeignKeys().ToList()) section.RemoveForeignKey(foreignKey);
                builder.Entity<LandingSection>().Property(x => x.Id).ValueGeneratedOnAdd()
                    .HasValueGenerator<TestIdGenerator>();
            }
        }

        private sealed class TestIdGenerator : Microsoft.EntityFrameworkCore.ValueGeneration.ValueGenerator<long>
        {
            private static long _next;
            public override bool GeneratesTemporaryValues => false;
            public override long Next(Microsoft.EntityFrameworkCore.ChangeTracking.EntityEntry entry) => Interlocked.Increment(ref _next);
        }
    }
}
