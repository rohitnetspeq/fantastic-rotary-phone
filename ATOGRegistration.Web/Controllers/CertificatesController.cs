using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using ATOGRegistration.Application.DTOs;
using ATOGRegistration.Http.Abstractions;
using ATOGRegistration.Shared.Models;
using ATOGRegistration.Web.Models.Certificates;
using Rotativa.AspNetCore;
using Rotativa.AspNetCore.Options;

namespace ATOGRegistration.Web.Controllers
{
    /// <summary>
    /// Licence / certificate documents and the other documents services issue (ID cards, permits): the PDF (Rotativa)
    /// or the printable page. Rendered from a designed template (Admin → Licences → Templates; the API fills it in,
    /// this page makes it safe and adds the QR code), or the service's own partial view (empty: _pvStandardCertificate)
    /// with <see cref="LicenceDocumentModel"/>. The API decides who may see it (holder, officers of the application, admins).
    /// </summary>
    [Authorize]
    public class CertificatesController : Controller
    {
        private const string DocumentPage = "~/Views/Certificates/Document.cshtml";

        private readonly IHttpService _httpService;
        private readonly IWebHostEnvironment _environment;
        private readonly ILogger<CertificatesController> _logger;

        public CertificatesController(IHttpService httpService, IWebHostEnvironment environment, ILogger<CertificatesController> logger)
        {
            _httpService = httpService;
            _environment = environment;
            _logger = logger;
        }

        /// <summary>The licence's PDF. Without wkhtmltopdf on the server, the printable page instead.</summary>
        [HttpGet]
        public async Task<IActionResult> Download(Guid id) => await PdfAsync(await LoadAsync($"api/licences/{id}/document"));

        /// <summary>The licence's printable page (browser print; also what the PDF is made from).</summary>
        [HttpGet]
        public async Task<IActionResult> Print(Guid id) => PageOf(await LoadAsync($"api/licences/{id}/document"));

        /// <summary>An issued document's PDF (ID card, permit…).</summary>
        [HttpGet]
        public async Task<IActionResult> DownloadDocument(Guid id) => await PdfAsync(await LoadAsync($"api/licences/documents/{id}/document"));

        [HttpGet]
        public async Task<IActionResult> PrintDocument(Guid id) => PageOf(await LoadAsync($"api/licences/documents/{id}/document"));

        private async Task<IActionResult> PdfAsync(LicenceDocumentDto? licence)
        {
            if (licence == null)
                return NotFound();

            var fileName = Safe(string.IsNullOrEmpty(licence.LicenceNumber) ? licence.Name : $"{licence.Name}-{licence.LicenceNumber}") + ".pdf";
            if (!System.IO.File.Exists(Path.Combine(_environment.WebRootPath, "Rotativa", OperatingSystem.IsWindows() ? "wkhtmltopdf.exe" : "wkhtmltopdf")))
            {
                _logger.LogWarning("wkhtmltopdf is not in wwwroot/Rotativa: {Name} {Number} shown as a printable page", licence.Name, licence.LicenceNumber);
                return PageOf(licence);
            }

            var pdf = new ViewAsPdf(DocumentPage, Model(licence, forPdf: true))
            {
                PageSize = Enum.TryParse<Size>(licence.PageSize, true, out var size) ? size : Size.A4,
                PageOrientation = licence.Landscape ? Orientation.Landscape : Orientation.Portrait,
                PageMargins = new Margins(10, 10, 10, 10),
                FileName = fileName
            };
            return File(await pdf.BuildFile(ControllerContext), "application/pdf", fileName);
        }

        private IActionResult PageOf(LicenceDocumentDto? licence) =>
            licence == null ? NotFound() : View(DocumentPage, Model(licence, forPdf: false));

        private LicenceDocumentModel Model(LicenceDocumentDto licence, bool forPdf)
        {
            var model = new LicenceDocumentModel(licence, VerifyUrl(licence), forPdf);
            if (!string.IsNullOrEmpty(licence.RenderedHtml))
            {
                model.TemplateHtml = DocumentTemplateHtml.Page(licence.RenderedHtml, string.IsNullOrEmpty(model.VerifyUrl) ? string.Empty : model.QrImage(), model.VerifyUrl);
                model.TemplateCss = DocumentTemplateHtml.Css(licence.RenderedCss);
            }
            return model;
        }

        private async Task<LicenceDocumentDto?> LoadAsync(string url)
        {
            var response = await _httpService.GetAsync<ApiResponseDto<LicenceDocumentDto>>(url);
            return response is { Success: true } ? response.Data : null;
        }

        /// <summary>The public verification page of the number (also printed as a QR code); none for a document without a number.</summary>
        private string VerifyUrl(LicenceDocumentDto licence) =>
            string.IsNullOrEmpty(licence.LicenceNumber) ? string.Empty
                : Url.Action("Licence", "Verify", new { number = licence.LicenceNumber }, Request.Scheme) ?? string.Empty;

        private static string Safe(string name) =>
            string.Concat(name.Select(c => char.IsLetterOrDigit(c) || c is '-' or '_' ? c : '-')).Trim('-');
    }
}
