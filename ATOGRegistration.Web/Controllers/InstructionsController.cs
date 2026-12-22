using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ViewEngines;
using ATOGRegistration.Web.Models.Instructions;
using System.Text.RegularExpressions;

namespace ATOGRegistration.Web.Controllers
{
    /// <summary>
    /// "Before you apply" pages: static views in Views/Instructions (see <see cref="InstructionsPageModel"/>).
    /// Nothing on them is saved.
    /// </summary>
    [Authorize]
    public class InstructionsController : Controller
    {
        private const string PageView = "~/Views/Instructions/Page.cshtml";
        private static readonly Regex ValidName = new("^[A-Za-z0-9_-]{1,100}$", RegexOptions.Compiled);

        private readonly ICompositeViewEngine _viewEngine;

        public InstructionsController(ICompositeViewEngine viewEngine)
        {
            _viewEngine = viewEngine;
        }

        /// <summary>
        /// The instructions view mapped to a form in "Instructions:Forms" for one kind of application (null: none).
        /// A form maps either one view for new applications ("formId": "EtradeLicence") or one per kind
        /// ("formId": { "New": "EtradeLicence", "Renewal": "EtradeRenewal", "Change": "EtradeChange", "Extension": "..." }).
        /// </summary>
        public static string? ViewNameFor(IConfiguration configuration, string? formId, string kind = InstructionKinds.New)
        {
            if (string.IsNullOrWhiteSpace(formId))
                return null;
            var mapped = configuration.GetSection("Instructions:Forms").GetSection(formId);
            var name = mapped.Value != null ? (kind == InstructionKinds.New ? mapped.Value : null) : mapped[kind];
            return string.IsNullOrWhiteSpace(name) ? null : name;
        }

        /// <summary>
        /// The page to open for a renewal / change / extension application already created: its instructions first
        /// (Proceed goes on to <paramref name="formUrl"/>), or the form itself when the form has none for that kind.
        /// </summary>
        public static string Before(IConfiguration configuration, IUrlHelper url, string formId, string kind, string formUrl)
        {
            var name = ViewNameFor(configuration, formId, kind);
            return name == null ? formUrl : url.Action("Index", "Instructions", new { name, next = formUrl })!;
        }

        // /Instructions/EtradeLicence?formId=... (a new application), ?next=/Forms/Edit?... (an application already
        // created: renewal, change, extension), neither: information only
        [HttpGet("Instructions/{name}")]
        public IActionResult Index(string name, string? formId, string? next)
        {
            var contentView = $"~/Views/Instructions/{name}.cshtml";
            if (!ValidName.IsMatch(name) || name.Equals("Page", StringComparison.OrdinalIgnoreCase) ||
                !_viewEngine.GetView(null, contentView, isMainPage: false).Success)
                return NotFound();

            var model = new InstructionsPageModel
            {
                Name = name,
                ContentView = contentView,
                FormId = formId,
                ProceedUrl = !string.IsNullOrWhiteSpace(next) && Url.IsLocalUrl(next) ? next
                    : string.IsNullOrWhiteSpace(formId) ? string.Empty : Url.Action("Submit", "Forms", new { id = formId, ack = 1 })!
            };
            return View(PageView, model);
        }
    }
}
