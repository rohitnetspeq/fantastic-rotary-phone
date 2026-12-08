using Microsoft.AspNetCore.Razor.TagHelpers;
using ATOGRegistration.Web.Services.Permission;

namespace ATOGRegistration.Web.TagHelpers
{
    /// <summary>
    /// Renders an element only when the signed-in user has the permission key.
    ///
    ///   &lt;a asp-permission="Master.Delete"&gt;Delete&lt;/a&gt;
    ///   &lt;td asp-permission="Master.Write,Master.Delete"&gt;   (commas = ANY of the keys)
    ///
    /// The element is not written to the page at all when the user lacks the key.
    /// Works on any element, including those inside partial views that are reloaded by AJAX.
    /// ATOGRegistration SuperAdmin always passes. An empty value means "no restriction".
    /// </summary>
    [HtmlTargetElement(Attributes = "asp-permission")]
    public class PermissionTagHelper : TagHelper
    {
        private readonly IUserPermissions _permissions;

        public PermissionTagHelper(IUserPermissions permissions)
        {
            _permissions = permissions;
        }

        [HtmlAttributeName("asp-permission")]
        public string? Permission { get; set; }

        // run before any other tag helper on the same element
        public override int Order => -1000;

        public override async Task ProcessAsync(TagHelperContext context, TagHelperOutput output)
        {
            var keys = (Permission ?? string.Empty)
                .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

            if (!await _permissions.HasAnyAsync(keys))
            {
                output.SuppressOutput();
            }
        }
    }
}