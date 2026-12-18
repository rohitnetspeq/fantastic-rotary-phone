using Microsoft.AspNetCore.Mvc;
using ATOGRegistration.Web.Models.PrintedForms;
using Rotativa.AspNetCore;
using Rotativa.AspNetCore.Options;
using System.Text.RegularExpressions;

namespace ATOGRegistration.Web.Services.PrintedForms
{
    /// <summary>
    /// A printed form as a response: the printable page, or its PDF (Rotativa) with the form's page size, orientation and
    /// footer on every page. Without wkhtmltopdf on the server, the printable page instead (like the certificates).
    /// </summary>
    public static class PrintedFormResults
    {
        public const string Page = "~/Views/Shared/PrintedForm/PrintedForm.cshtml";

        public static IActionResult PageOf(Controller controller, PrintedFormModel model)
        {
            model.ForPdf = false;
            return controller.View(Page, model);
        }

        public static async Task<IActionResult> PdfAsync(Controller controller, IWebHostEnvironment environment, ILogger logger, PrintedFormModel model, string fileName)
        {
            if (!File.Exists(Path.Combine(environment.WebRootPath, "Rotativa", OperatingSystem.IsWindows() ? "wkhtmltopdf.exe" : "wkhtmltopdf")))
            {
                logger.LogWarning("wkhtmltopdf is not in wwwroot/Rotativa: {Title} shown as a printable page", model.Title);
                return PageOf(controller, model);
            }

            model.ForPdf = true;
            var settings = model.Settings;
            var footer = string.IsNullOrWhiteSpace(settings.FooterText) ? string.Empty : Quote(settings.FooterText!) + " ";
            var name = Safe(fileName) + ".pdf";
            var pdf = new ViewAsPdf(Page, model)
            {
                PageSize = Enum.TryParse<Size>(settings.PageSize, true, out var size) ? size : Size.A4,
                PageOrientation = settings.Landscape ? Orientation.Landscape : Orientation.Portrait,
                PageMargins = new Margins(12, 12, 14, 12),
                CustomSwitches = $"--footer-left \"{footer}\" --footer-right \"Page [page] of [topage]\" --footer-font-size 8 --footer-spacing 4",
                FileName = name
            };
            return controller.File(await pdf.BuildFile(controller.ControllerContext), "application/pdf", name);
        }

        /// <summary>A footer text safe inside the wkhtmltopdf switch (no quotes or switch-like text).</summary>
        private static string Quote(string text) => Regex.Replace(text.Replace('"', '\'').Replace('\\', '/'), @"\s+", " ").Trim();

        private static string Safe(string name)
        {
            var safe = Regex.Replace(name, @"[^\w\-]+", "-").Trim('-');
            return safe.Length == 0 ? "form" : safe.Length > 80 ? safe[..80] : safe;
        }
    }
}
