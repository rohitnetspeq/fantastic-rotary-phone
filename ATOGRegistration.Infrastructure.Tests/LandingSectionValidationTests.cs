using ATOGRegistration.CMS.Models;
using ATOGRegistration.CMS.Services;

namespace ATOGRegistration.Infrastructure.Tests
{
    public class LandingSectionValidationTests
    {
        [Theory]
        [InlineData(LandingLayouts.Cards)]
        [InlineData(LandingLayouts.Steps)]
        [InlineData(LandingLayouts.Resources)]
        [InlineData(LandingLayouts.Accordion)]
        public void Supported_item_layouts_accept_multiple_items(string layout)
        {
            var request = new SaveLandingSectionRequest
            {
                Title = "Section", Layout = layout,
                Content = new LandingContent { Items = new() { new() { Title = "First" }, new() { Title = "Second" } } }
            };
            LandingSectionValidation.ValidateAndSanitize(request, true);
            Assert.Equal(2, request.Content.Items.Count);
        }

        [Fact]
        public void Existing_saved_content_without_portal_actions_remains_valid()
        {
            var content = System.Text.Json.JsonSerializer.Deserialize<LandingContent>(
                "{\"Items\":[{\"Title\":\"Existing card\"}]}")!;
            LandingSectionValidation.ValidateAndSanitize(new SaveLandingSectionRequest { Title = "Existing", Content = content }, true);
            Assert.Null(content.Presentation);
            Assert.Empty(content.Actions);
            Assert.Empty(content.Items[0].Actions);
        }

        [Theory]
        [InlineData("hero")]
        [InlineData("highlights")]
        [InlineData("registration")]
        [InlineData("quick-links")]
        public void Card_variants_accept_typed_portal_actions(string variant)
        {
            var id = Guid.NewGuid();
            var request = new SaveLandingSectionRequest
            {
                Title = "Portal",
                Content = new LandingContent
                {
                    Presentation = variant,
                    Actions = new() { new() { Label = "Sign in", Kind = "sign-in" } },
                    Items = new() { new() { Title = "Form", Actions = new() {
                        new() { Label = "Apply", Kind = "apply", Target = id.ToString("B") }
                    } } }
                }
            };
            LandingSectionValidation.ValidateAndSanitize(request, true);
            Assert.Equal(id.ToString("D"), request.Content.Items[0].Actions[0].Target);
        }

        [Theory]
        [InlineData("apply", "https://example.com")]
        [InlineData("section", "javascript:alert(1)")]
        [InlineData("sign-in", "https://example.com")]
        [InlineData("unknown", null)]
        public void Unsafe_or_invalid_portal_actions_are_rejected(string kind, string? target)
        {
            var request = new SaveLandingSectionRequest
            {
                Title = "Portal",
                Content = new LandingContent { Actions = new() {
                    new() { Label = "Action", Kind = kind, Target = target }
                } }
            };
            Assert.Throws<ArgumentException>(() => LandingSectionValidation.ValidateAndSanitize(request, false));
        }

        [Fact]
        public void Non_card_presentations_are_rejected()
        {
            var request = new SaveLandingSectionRequest
            {
                Title = "Portal", Layout = LandingLayouts.Steps,
                Content = new LandingContent { Presentation = "hero" }
            };
            Assert.Throws<ArgumentException>(() => LandingSectionValidation.ValidateAndSanitize(request, false));
        }

        [Fact]
        public void Content_and_detail_pages_are_sanitized_and_linked_by_key()
        {
            var key = Guid.NewGuid().ToString("N");
            var request = new SaveLandingSectionRequest
            {
                Title = "Cards", Layout = LandingLayouts.Cards,
                Content = new LandingContent { Items = new() { new() { Title = "Documents", Html = "<p onclick='x()'>Brief</p><script>x()</script>", DetailPageKey = key } } },
                DetailPages = new() { new() { Key = key, Title = "Details", Html = "<p>First</p><table><tr><td>Document</td></tr></table><script>x()</script>" } }
            };
            LandingSectionValidation.ValidateAndSanitize(request, true);
            Assert.DoesNotContain("onclick", request.Content.Items[0].Html!);
            Assert.DoesNotContain("script", request.DetailPages[0].Html);
            Assert.Contains("<table>", request.DetailPages[0].Html);
            Assert.Equal(key, request.Content.Items[0].DetailPageKey);
        }

        [Fact]
        public void Empty_drafts_can_be_saved_but_not_published()
        {
            var request = new SaveLandingSectionRequest { Title = "Service Details", Layout = LandingLayouts.Cards };
            LandingSectionValidation.ValidateAndSanitize(request, false);
            Assert.Throws<ArgumentException>(() => LandingSectionValidation.ValidateAndSanitize(request, true));
        }

        [Fact]
        public void Rich_text_requires_content_and_removes_unsafe_markup()
        {
            var request = new SaveLandingSectionRequest { Title = "Text", Layout = LandingLayouts.RichText, Content = new LandingContent { Html = "<p>Hello</p><script>bad()</script>" } };
            LandingSectionValidation.ValidateAndSanitize(request, true);
            Assert.Contains("<p>Hello</p>", request.Content.Html);
            Assert.DoesNotContain("script", request.Content.Html);
        }

        [Fact]
        public void Landing_icons_survive_repeated_sanitization_while_unsafe_markup_is_removed()
        {
            var request = new SaveLandingSectionRequest
            {
                Title = "Contact",
                Layout = LandingLayouts.RichText,
                Content = new LandingContent
                {
                    Html = "<p><i class='fa-solid fa-phone' onclick='alert(1)'></i> Call us</p>" +
                           "<i class='fa-solid fa-user fa-phone'></i><i class='fa-solid fa-unknown'></i>" +
                           "<p class='fa-solid fa-phone' style='color:red'>Text</p><script>bad()</script>"
                }
            };
            LandingSectionValidation.ValidateAndSanitize(request, true);
            var sanitized = request.Content.Html!;
            Assert.Contains("class=\"fa-solid fa-phone\"", sanitized);
            Assert.Contains("aria-hidden=\"true\"", sanitized);
            Assert.DoesNotContain("onclick", sanitized);
            Assert.DoesNotContain("style=", sanitized);
            Assert.DoesNotContain("script", sanitized);
            Assert.DoesNotContain("fa-unknown", sanitized);
            Assert.DoesNotContain("<p class=", sanitized);
            Assert.DoesNotContain("fa-user fa-phone", sanitized);
            LandingSectionValidation.ValidateAndSanitize(request, true);
            Assert.Equal(sanitized, request.Content.Html);
        }

        [Fact]
        public void Card_fields_are_optional_and_icons_must_be_approved()
        {
            var request = new SaveLandingSectionRequest
            {
                Title = "Cards",
                Content = new LandingContent { Items = new() { new() { Title = "Office", Icon = "building", PillLabel = " Local ", FooterText = " Contact us " } } }
            };
            LandingSectionValidation.ValidateAndSanitize(request, true);
            var item = request.Content.Items[0];
            Assert.Equal("building", item.Icon);
            Assert.Equal("Local", item.PillLabel);
            Assert.Equal("Contact us", item.FooterText);
            item.Icon = "building invalid-class";
            Assert.Throws<ArgumentException>(() => LandingSectionValidation.ValidateAndSanitize(request, false));
            item.Icon = null;
            item.PillLabel = null;
            item.FooterText = null;
            LandingSectionValidation.ValidateAndSanitize(request, true);
        }

        [Fact]
        public void Historic_expiry_dates_do_not_block_resource_publication()
        {
            var item = new LandingContentItem { Title = "Notice", PublicationDate = new DateTime(2026, 12, 22), ExpiryDate = new DateTime(2025, 1, 1) };
            var request = new SaveLandingSectionRequest { Title = "Resources", Layout = LandingLayouts.Resources, Content = new LandingContent { Items = new() { item } } };
            LandingSectionValidation.ValidateAndSanitize(request, true);
            Assert.Equal(new DateTime(2025, 1, 1), item.ExpiryDate);
        }

        [Fact]
        public void Invalid_layouts_missing_detail_pages_and_unsafe_urls_are_rejected()
        {
            var request = new SaveLandingSectionRequest { Title = "Section", Layout = "unknown" };
            Assert.Throws<ArgumentException>(() => LandingSectionValidation.ValidateAndSanitize(request, false));
            request.Layout = LandingLayouts.Cards;
            request.Content.Items.Add(new LandingContentItem { Title = "Card", DetailPageKey = Guid.NewGuid().ToString("N") });
            Assert.Throws<ArgumentException>(() => LandingSectionValidation.ValidateAndSanitize(request, false));
            request.Content.Items[0].DetailPageKey = null;
            request.Content.Items[0].ExternalUrl = "javascript:alert(1)";
            Assert.Throws<ArgumentException>(() => LandingSectionValidation.ValidateAndSanitize(request, false));
        }

        [Fact]
        public void Duplicate_detail_keys_and_multiple_action_targets_are_rejected()
        {
            var key = Guid.NewGuid().ToString("N");
            var request = new SaveLandingSectionRequest
            {
                Title = "Cards", Layout = LandingLayouts.Cards,
                Content = new LandingContent { Items = new() { new() { Title = "Card", DetailPageKey = key, ExternalUrl = "https://example.com" } } },
                DetailPages = new() { new() { Key = key, Title = "Detail", Html = "<p>Text</p>" } }
            };
            Assert.Throws<ArgumentException>(() => LandingSectionValidation.ValidateAndSanitize(request, false));
            request.Content.Items[0].ExternalUrl = null;
            request.DetailPages.Add(new LandingDetailPageInput { Key = key, Title = "Duplicate", Html = "<p>Text</p>" });
            Assert.Throws<ArgumentException>(() => LandingSectionValidation.ValidateAndSanitize(request, false));
        }
    }
}
