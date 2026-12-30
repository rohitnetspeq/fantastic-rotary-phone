using Ganss.Xss;
using System.Net;

namespace ATOGRegistration.Web.Models.Certificates
{
    /// <summary>
    /// A designed template rendered by the API (Admin → Licences → Templates), made safe to show on this site: no
    /// scripts, event handlers or frames; data addresses only for images (the photos and QR code put in). Then the QR
    /// code and the verification address are filled in (placeholders of ATOGRegistration.Licensing.Services.DocumentModel).
    /// </summary>
    public static class DocumentTemplateHtml
    {
        private const string QrPlaceholder = "__DOC_QR__";
        private const string VerifyUrlPlaceholder = "__DOC_VERIFY_URL__";

        public static string Page(string renderedHtml, string qrImage, string verifyUrl) =>
            Safe(renderedHtml)
                .Replace(QrPlaceholder, qrImage, StringComparison.Ordinal)
                .Replace(VerifyUrlPlaceholder, WebUtility.HtmlEncode(verifyUrl), StringComparison.Ordinal);

        /// <summary>Rendered template HTML without scripts, event handlers or frames; data addresses for images only.</summary>
        public static string Safe(string renderedHtml)
        {
            var sanitizer = new HtmlSanitizer();
            sanitizer.AllowedSchemes.Add("data");
            sanitizer.AllowedAttributes.Add("class");
            sanitizer.FilterUrl += (_, e) =>
            {
                if (e.OriginalUrl.StartsWith("data:", StringComparison.OrdinalIgnoreCase)
                    && !(e.Tag.TagName.Equals("IMG", StringComparison.OrdinalIgnoreCase) && e.OriginalUrl.StartsWith("data:image/", StringComparison.OrdinalIgnoreCase)))
                    e.SanitizedUrl = null;
            };
            return sanitizer.Sanitize(renderedHtml);
        }

        /// <summary>The template's styles for a &lt;style&gt; block: nothing that could close it.</summary>
        public static string Css(string? css) =>
            string.IsNullOrWhiteSpace(css) ? string.Empty : css.Replace("</", string.Empty, StringComparison.Ordinal).Replace("<!--", string.Empty, StringComparison.Ordinal);
    }
}
