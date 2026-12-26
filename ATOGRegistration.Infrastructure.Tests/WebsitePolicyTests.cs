using Microsoft.EntityFrameworkCore;
using ATOGRegistration.CMS.Data;
using ATOGRegistration.CMS.Models;
using ATOGRegistration.CMS.Services;

namespace ATOGRegistration.Infrastructure.Tests
{
    public class WebsitePolicyTests
    {
        [Fact]
        public async Task Publishing_one_draft_preserves_other_policies()
        {
            await using var db = CreateContext();
            db.WebsitePolicies.AddRange(
                Policy("terms", "New terms", "Old terms"),
                Policy("privacy", "New privacy", "Old privacy"));
            await db.SaveChangesAsync();
            var service = new WebsitePolicyService(db);
            var draft = await service.GetDraftAsync("terms", default);
            await service.PublishAsync("terms", draft!.Version!, "editor", default);
            var policies = await service.GetPublishedAsync(default);
            Assert.Equal(2, policies.Count);
            Assert.Equal("New terms", policies.Single(x => x.Key == "terms").Title);
            Assert.Equal("Old privacy", policies.Single(x => x.Key == "privacy").Title);
        }

        [Fact]
        public async Task Draft_is_not_public_and_html_is_sanitized_before_saving()
        {
            await using var db = CreateContext();
            var service = new WebsitePolicyService(db);
            var draft = await service.CreateDraftAsync(new SavePolicyDraftRequest
            {
                Title = "A new policy",
                Html = "<p onclick=\"alert(1)\">Hello <strong>reader</strong></p><p>Second paragraph</p><ul><li>Third line</li></ul><script>alert(1)</script><a href=\"javascript:alert(1)\">bad</a><table><tbody><tr><th scope=\"col\">Fee</th><td>10</td></tr></tbody></table>"
            }, "editor", default);
            Assert.Empty(await service.GetPublishedAsync(default));
            Assert.Equal(32, draft.Key.Length);
            Assert.Contains("<strong>reader</strong>", draft.Html);
            Assert.Contains("<p>Second paragraph</p>", draft.Html);
            Assert.Contains("<li>Third line</li>", draft.Html);
            Assert.Contains("<table>", draft.Html);
            Assert.DoesNotContain("onclick", draft.Html, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("<script", draft.Html, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("javascript:", draft.Html, StringComparison.OrdinalIgnoreCase);
        }

        [Fact]
        public async Task Invalid_keys_are_rejected_and_missing_keys_return_no_draft()
        {
            await using var db = CreateContext();
            var service = new WebsitePolicyService(db);
            Assert.Null(await service.GetDraftAsync("unknown", default));
            await Assert.ThrowsAsync<ArgumentException>(() => service.GetDraftAsync("", default));
            await Assert.ThrowsAsync<ArgumentException>(() => service.GetDraftAsync("../invalid", default));
        }

        [Fact]
        public async Task Saving_a_new_draft_does_not_change_the_published_policy()
        {
            await using var db = CreateContext();
            db.WebsitePolicies.Add(Policy("terms", "Original draft", "Published title"));
            await db.SaveChangesAsync();
            var service = new WebsitePolicyService(db);
            var original = await service.GetDraftAsync("terms", default);

            var saved = await service.SaveDraftAsync("terms", new SavePolicyDraftRequest
            {
                Title = "Revised draft",
                Html = "<p>Not yet published</p>",
                Version = original!.Version
            }, "editor", default);

            var published = Assert.Single(await service.GetPublishedAsync(default));
            Assert.Equal("Revised draft", saved.Title);
            Assert.Equal("Published title", published.Title);
            Assert.Equal("<p>Published</p>", published.Html);
        }

        [Fact]
        public async Task Invalid_versions_and_missing_drafts_cannot_be_published()
        {
            await using var db = CreateContext();
            db.WebsitePolicies.Add(Policy("terms", "Draft", "Published"));
            await db.SaveChangesAsync();
            var service = new WebsitePolicyService(db);

            await Assert.ThrowsAsync<ArgumentException>(() => service.PublishAsync("terms", "invalid", "editor", default));
            await Assert.ThrowsAsync<KeyNotFoundException>(() => service.PublishAsync("privacy", Convert.ToBase64String(new byte[8]), "editor", default));
            await Assert.ThrowsAsync<DbUpdateConcurrencyException>(() => service.SaveDraftAsync("privacy", new SavePolicyDraftRequest
            {
                Title = "Privacy",
                Html = "<p>Draft</p>",
                Version = Convert.ToBase64String(new byte[8])
            }, "editor", default));
            Assert.Null(await service.GetDraftAsync("privacy", default));
        }

        [Fact]
        public async Task List_and_delete_include_custom_and_legacy_policies()
        {
            await using var db = CreateContext();
            var service = new WebsitePolicyService(db);
            var created = await service.CreateDraftAsync(new SavePolicyDraftRequest { Title = "Custom policy", Html = "<p>Content</p>" }, "editor", default);
            var saved = await db.WebsitePolicies.SingleAsync(x => x.Key == created.Key);
            saved.RowVersion = new byte[8];
            db.WebsitePolicies.Add(Policy("privacy", "Privacy draft", "Privacy published"));
            await db.SaveChangesAsync();

            var items = await service.GetAllAsync(default);
            Assert.Equal(2, items.Count);
            Assert.False(items.Single(x => x.Key == created.Key).IsPublished);
            Assert.True(items.Single(x => x.Key == "privacy").IsPublished);
            await service.DeleteAsync("privacy", items.Single(x => x.Key == "privacy").Version, default);
            Assert.Empty(await service.GetPublishedAsync(default));
            Assert.Single(await service.GetAllAsync(default));
            await Assert.ThrowsAsync<KeyNotFoundException>(() => service.DeleteAsync("privacy", Convert.ToBase64String(new byte[8]), default));
        }

        [Fact]
        public async Task Custom_policy_can_be_published_updated_and_deleted()
        {
            await using var db = CreateContext();
            var service = new WebsitePolicyService(db);
            var created = await service.CreateDraftAsync(new SavePolicyDraftRequest
            {
                Title = "A custom policy",
                Html = "<p>First paragraph</p><p>Second paragraph</p><table><tbody><tr><td>Table value</td></tr></tbody></table>"
            }, "editor", default);
            var entity = await db.WebsitePolicies.SingleAsync(x => x.Key == created.Key);
            entity.RowVersion = new byte[8];
            await db.SaveChangesAsync();
            var version = Convert.ToBase64String(entity.RowVersion);
            await service.PublishAsync(created.Key, version, "editor", default);
            var published = Assert.Single(await service.GetPublishedAsync(default));
            Assert.Equal(created.Key, published.Key);
            Assert.Contains("Second paragraph", published.Html);
            Assert.Contains("Table value", published.Html);
            await service.SaveDraftAsync(created.Key, new SavePolicyDraftRequest
            {
                Title = "Revised title", Html = "<p>Unpublished edit</p>", Version = version
            }, "editor", default);
            Assert.Equal("A custom policy", Assert.Single(await service.GetPublishedAsync(default)).Title);
            await service.DeleteAsync(created.Key, version, default);
            Assert.Empty(await service.GetPublishedAsync(default));
            Assert.Empty(await service.GetAllAsync(default));
        }

        [Fact]
        public async Task Deleting_a_changed_policy_is_rejected()
        {
            var options = new DbContextOptionsBuilder<CmsDbContext>().UseInMemoryDatabase(Guid.NewGuid().ToString()).Options;
            await using var first = new CmsDbContext(options);
            first.WebsitePolicies.Add(Policy("privacy", "Draft", "Published"));
            await first.SaveChangesAsync();
            var oldVersion = (await new WebsitePolicyService(first).GetAllAsync(default)).Single().Version;
            await using (var second = new CmsDbContext(options))
            {
                var policy = await second.WebsitePolicies.SingleAsync();
                policy.RowVersion = new byte[] { 1, 0, 0, 0, 0, 0, 0, 0 };
                await second.SaveChangesAsync();
            }
            await Assert.ThrowsAsync<DbUpdateConcurrencyException>(() => new WebsitePolicyService(first).DeleteAsync("privacy", oldVersion, default));
            await using var check = new CmsDbContext(options);
            Assert.Single(await check.WebsitePolicies.ToListAsync());
        }

        private static CmsDbContext CreateContext() => new(new DbContextOptionsBuilder<CmsDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString()).Options);

        private static WebsitePolicy Policy(string key, string draft, string published) => new()
        {
            Key = key, DraftTitle = draft, DraftHtml = "<p>Draft</p>",
            PublishedTitle = published, PublishedHtml = "<p>Published</p>", PublishedAt = DateTime.UtcNow,
            UpdatedAt = DateTime.UtcNow, UpdatedBy = "editor", RowVersion = new byte[8]
        };
    }
}
