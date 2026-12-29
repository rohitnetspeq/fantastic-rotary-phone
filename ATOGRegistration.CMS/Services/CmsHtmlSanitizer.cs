using Ganss.Xss;
using AngleSharp.Dom;
using ATOGRegistration.Shared.Models;

namespace ATOGRegistration.CMS.Services
{
    internal static class CmsHtmlSanitizer
    {
        public static string Sanitize(string html)
            => CreateSanitizer().Sanitize(html);

        public static string SanitizeLanding(string html)
        {
            var sanitizer = CreateSanitizer();
            sanitizer.AllowedTags.Add("div");
            sanitizer.AllowedTags.Add("span");
            sanitizer.AllowedTags.Add("pre");
            sanitizer.AllowedTags.Add("code");
            sanitizer.AllowedAttributes.Add("class");
            sanitizer.AllowedClasses.Add("fa-solid");
            foreach (var icon in LandingIconCatalog.Icons) sanitizer.AllowedClasses.Add("fa-" + icon.Key);
            sanitizer.PostProcessNode += (_, args) =>
            {
                if (args.Node is not IElement element || !element.HasAttribute("class")) return;
                var classes = element.ClassName?.Split(' ', StringSplitOptions.RemoveEmptyEntries) ?? Array.Empty<string>();
                var iconClasses = classes.Where(x => x.StartsWith("fa-", StringComparison.Ordinal) && x != "fa-solid").ToArray();
                if (element.LocalName == "i" && classes.Length == 2 && classes.Contains("fa-solid") &&
                    iconClasses.Length == 1 && LandingIconCatalog.Contains(iconClasses[0].Substring(3)) && !element.HasChildNodes)
                {
                    element.SetAttribute("class", "fa-solid " + iconClasses[0]);
                    element.SetAttribute("aria-hidden", "true");
                }
                else element.RemoveAttribute("class");
            };
            return sanitizer.Sanitize(html);
        }

        private static HtmlSanitizer CreateSanitizer()
        {
            var sanitizer = new HtmlSanitizer();
            sanitizer.AllowedTags.Clear();
            foreach (var tag in new[] { "p", "br", "strong", "b", "em", "i", "u", "ul", "ol", "li", "h2", "h3", "h4", "blockquote", "a", "table", "thead", "tbody", "tr", "th", "td" })
                sanitizer.AllowedTags.Add(tag);
            sanitizer.AllowedAttributes.Clear();
            foreach (var attribute in new[] { "href", "title", "colspan", "rowspan", "scope" })
                sanitizer.AllowedAttributes.Add(attribute);
            sanitizer.AllowedSchemes.Clear();
            sanitizer.AllowedSchemes.Add("http");
            sanitizer.AllowedSchemes.Add("https");
            sanitizer.AllowedSchemes.Add("mailto");
            return sanitizer;
        }
    }
}
