using ATOGRegistration.CMS.Models;
using ATOGRegistration.Shared.Models;

namespace ATOGRegistration.CMS.Services
{
    public static class LandingSectionValidation
    {
        public const int CurrentContentVersion = 1;
        private const int MaxHtmlLength = 100000;

        public static void ValidateAndSanitize(SaveLandingSectionRequest request, bool forPublication)
        {
            ArgumentNullException.ThrowIfNull(request);
            request.Title = RequiredText(request.Title, 200, "Section title");
            request.Subtitle = OptionalText(request.Subtitle, 500, "Subtitle");
            request.Eyebrow = OptionalText(request.Eyebrow, 200, "Eyebrow");
            request.NavigationLabel = OptionalText(request.NavigationLabel, 200, "Navigation label");
            if (request.DesiredOrder < 0 || request.DesiredOrder > 10000)
                throw new ArgumentException("The section position must be between 0 and 10000.");
            if (request.Layout is not (LandingLayouts.Cards or LandingLayouts.Steps or LandingLayouts.Resources or LandingLayouts.Accordion or LandingLayouts.RichText))
                throw new ArgumentException("Select a supported section layout.");
            if (request.Content == null || request.Content.Items == null || request.DetailPages == null)
                throw new ArgumentException("Section content and detail pages are required.");
            if (request.Content.Items.Count > 200 || request.DetailPages.Count > 200)
                throw new ArgumentException("A section cannot contain more than 200 items or detail pages.");

            request.Content.Presentation = OptionalText(request.Content.Presentation, 30, "Presentation");
            if (request.Content.Presentation is not (null or "hero" or "highlights" or "registration" or "quick-links"))
                throw new ArgumentException("Select a supported presentation.");
            if (request.Content.Presentation != null && request.Layout != LandingLayouts.Cards)
                throw new ArgumentException("Presentation variants are supported by card sections only.");
            ValidateActions(request.Content.Actions);

            request.Content.Html = CleanHtml(request.Content.Html, "Section content");
            if (request.Layout == LandingLayouts.RichText && request.Content.Items.Count != 0)
                throw new ArgumentException("A rich text section cannot contain layout items.");
            if (request.Layout != LandingLayouts.RichText && !string.IsNullOrWhiteSpace(request.Content.Html))
                throw new ArgumentException("Section-level rich text is only supported by the rich text layout.");
            if (forPublication && request.Layout == LandingLayouts.RichText && string.IsNullOrWhiteSpace(request.Content.Html))
                throw new ArgumentException("Add section content before publishing.");
            if (forPublication && request.Layout != LandingLayouts.RichText && request.Content.Items.Count == 0)
                throw new ArgumentException("Add at least one item before publishing.");

            var pageKeys = new HashSet<string>(StringComparer.Ordinal);
            foreach (var page in request.DetailPages)
            {
                if (page == null || !IsKey(page.Key) || !pageKeys.Add(page.Key))
                    throw new ArgumentException("Each detail page needs a unique valid key.");
                page.Title = RequiredText(page.Title, 200, "Detail page title");
                page.Html = CleanHtml(page.Html, "Detail page content") ?? string.Empty;
                if (forPublication && string.IsNullOrWhiteSpace(page.Html))
                    throw new ArgumentException("Detail pages must have content before publishing.");
            }
            if (request.Layout != LandingLayouts.Cards && request.DetailPages.Count != 0)
                throw new ArgumentException("Detail pages are only supported by card sections.");

            foreach (var item in request.Content.Items)
            {
                if (item == null) throw new ArgumentException("Section items cannot be empty.");
                ValidateActions(item.Actions);
                if (request.Layout != LandingLayouts.Cards && item.Actions.Count > 0)
                    throw new ArgumentException("Portal actions on items are supported by cards only.");
                item.Title = RequiredText(item.Title, 200, "Item title");
                item.Html = CleanHtml(item.Html, "Item content");
                item.Icon = OptionalText(item.Icon, 50, "Card icon");
                item.PillLabel = OptionalText(item.PillLabel, 100, "Card label");
                item.FooterText = OptionalText(item.FooterText, 500, "Card footer");
                if (item.Icon != null && !LandingIconCatalog.Contains(item.Icon))
                    throw new ArgumentException("Select a supported card icon.");
                if (request.Layout != LandingLayouts.Cards && (item.Icon != null || item.PillLabel != null || item.FooterText != null))
                    throw new ArgumentException("Card icon, label and footer are only supported by card sections.");
                item.Category = OptionalText(item.Category, 200, "Resource category");
                item.ActionLabel = OptionalText(item.ActionLabel, 100, "Action label");
                item.ExternalUrl = OptionalText(item.ExternalUrl, 2048, "External URL");
                if (item.ExternalUrl != null && (!Uri.TryCreate(item.ExternalUrl, UriKind.Absolute, out var url) ||
                    (url.Scheme != Uri.UriSchemeHttp && url.Scheme != Uri.UriSchemeHttps)))
                    throw new ArgumentException("External links must be absolute HTTP or HTTPS URLs.");
                if (item.DetailPageKey != null && (!IsKey(item.DetailPageKey) || !pageKeys.Contains(item.DetailPageKey)))
                    throw new ArgumentException("A card refers to a missing detail page.");
                if (item.AssetKey != null && !IsKey(item.AssetKey))
                    throw new ArgumentException("Invalid asset key.");
                var targets = (item.ExternalUrl != null ? 1 : 0) + (item.DetailPageKey != null ? 1 : 0) + (item.AssetKey != null ? 1 : 0);
                if (request.Content.Presentation == "hero" && targets > 0)
                    throw new ArgumentException("Hero cards use portal actions instead of legacy links.");
                if (targets > 1) throw new ArgumentException("Each item can have only one action target.");
                if (item.DetailPageKey != null && request.Layout != LandingLayouts.Cards)
                    throw new ArgumentException("Only cards can link to detail pages.");
                if (item.AssetKey != null && request.Layout != LandingLayouts.Resources)
                    throw new ArgumentException("Only resources can reference uploaded files.");
            }
        }

        private static void ValidateActions(List<LandingAction>? actions)
        {
            if (actions == null || actions.Count > 3)
                throw new ArgumentException("Add up to three portal actions.");
            foreach (var action in actions)
            {
                if (action == null) throw new ArgumentException("Action cannot be empty.");
                action.Label = RequiredText(action.Label, 100, "Action label");
                action.Target = OptionalText(action.Target, 100, "Action target");
                switch (action.Kind)
                {
                    case "apply":
                        if (!Guid.TryParse(action.Target, out var formId) || formId == Guid.Empty)
                            throw new ArgumentException("Enter a valid form definition ID.");
                        action.Target = formId.ToString("D");
                        break;
                    case "section":
                        if (!IsKey(action.Target))
                            throw new ArgumentException("Enter a valid landing section key.");
                        break;
                    case "sign-in":
                    case "dashboard":
                        if (action.Target != null)
                            throw new ArgumentException("This action does not need a target.");
                        break;
                    default:
                        throw new ArgumentException("Select a supported portal action.");
                }
            }
        }

        public static bool IsKey(string? value) => value != null && Guid.TryParseExact(value, "N", out _) && value == value.ToLowerInvariant();

        private static string RequiredText(string? value, int limit, string name) =>
            OptionalText(value, limit, name) ?? throw new ArgumentException($"{name} is required.");

        private static string? OptionalText(string? value, int limit, string name)
        {
            if (string.IsNullOrWhiteSpace(value)) return null;
            if (value.Length > limit) throw new ArgumentException($"{name} is too long.");
            return value.Trim();
        }

        private static string? CleanHtml(string? value, string name)
        {
            if (string.IsNullOrWhiteSpace(value)) return null;
            if (value.Length > MaxHtmlLength) throw new ArgumentException($"{name} is too long.");
            var cleaned = CmsHtmlSanitizer.SanitizeLanding(value);
            return string.IsNullOrWhiteSpace(cleaned) ? null : cleaned;
        }
    }
}
