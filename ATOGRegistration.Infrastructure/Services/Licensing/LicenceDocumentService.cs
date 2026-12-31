using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using ATOGRegistration.Application.DTOs;
using ATOGRegistration.Application.Interfaces;
using ATOGRegistration.Domain.Entities;
using ATOGRegistration.Infrastructure.Data;
using ATOGRegistration.Licensing.Interfaces;
using ATOGRegistration.Licensing.Models.Enums;
using ATOGRegistration.Licensing.Services;
using ATOGRegistration.Shared.Models;
using ATOGRegistration.Workflow.Interfaces;
using System.Text;
using System.Text.Json.Nodes;

namespace ATOGRegistration.Infrastructure.Services.Licensing
{
    /// <summary>
    /// What a licence / certificate or an issued document needs to print, for any service: the record, its page
    /// settings and the details fixed when it was issued. A designed template (Admin → Licences → Templates) is
    /// rendered here, its images (photos, the final approver's signature and stamp) put in as data; a Razor view is rendered by the Web app. Given to
    /// the holder (documents: when their type allows), to administrators, and to officers who acted on the application
    /// or can act on it now; refused to anyone else. The Web app makes the PDF with Rotativa.
    /// </summary>
    public class LicenceDocumentService
    {
        private const long MaxImageBytes = 3 * 1024 * 1024;
        private const string NoImage = "data:image/gif;base64,R0lGODlhAQABAIAAAAAAAP///yH5BAEAAAAALAAAAAABAAEAAAIBRAA7";


        // The template editor's preview, where the application's approver has none (or no application is chosen)
        private static readonly string SampleSignature = Sample("<path d='M10 45 C30 5 40 5 38 40 S60 20 70 35 S95 45 110 25 S140 40 190 30' fill='none' stroke='#1e3a8a' stroke-width='2'/><text x='100' y='57' font-size='10' text-anchor='middle' fill='#6b7280'>Sample signature</text>", 200, 60);
        private static readonly string SampleStamp = Sample("<circle cx='60' cy='60' r='56' fill='none' stroke='#6d28d9' stroke-width='3'/><circle cx='60' cy='60' r='42' fill='none' stroke='#6d28d9'/><text x='60' y='64' font-size='12' text-anchor='middle' fill='#6d28d9'>Sample stamp</text>", 120, 120);

        private readonly ILicensingService _licensing;
        private readonly IDocumentIssuingService _documents;
        private readonly IWorkflowQueryService _workflow;
        private readonly LicenceSnapshotBuilder _snapshots;
        private readonly IFileStorageService _files;
        private readonly IUserSignatureService _signatures;
        private readonly ApplicationDbContext _dbContext;
        private readonly ILogger<LicenceDocumentService> _logger;

        public LicenceDocumentService(ILicensingService licensing, IDocumentIssuingService documents, IWorkflowQueryService workflow, LicenceSnapshotBuilder snapshots,
            IFileStorageService files, IUserSignatureService signatures, ApplicationDbContext dbContext, ILogger<LicenceDocumentService> logger)
        {
            _licensing = licensing;
            _documents = documents;
            _workflow = workflow;
            _snapshots = snapshots;
            _files = files;
            _signatures = signatures;
            _dbContext = dbContext;
            _logger = logger;
        }

        /// <summary>A licence's document.</summary>
        public async Task<Result<LicenceDocumentDto>> GetAsync(Guid licenceId, string userId, bool isAdmin, CancellationToken cancellationToken = default)
        {
            var licence = await _licensing.GetAsync(licenceId, cancellationToken);
            if (licence == null)
                return Result<LicenceDocumentDto>.Fail("The licence was not found.");
            var settings = await _licensing.GetSettingsAsync(licence.ServiceCode, cancellationToken);
            var holderMay = licence.HolderUserId == userId && (settings?.ApplicantCanDownload ?? true);
            if (!isAdmin && !holderMay && !await IsOfficerAsync(licence.SubjectId, userId, cancellationToken))
                return Result<LicenceDocumentDto>.Fail("The licence was not found.");

            // Recorded before snapshots were kept: what the application holds now
            var snapshot = await _licensing.GetSnapshotAsync(licenceId, cancellationToken)
                ?? await _snapshots.BuildAsync(licence.SubjectId, cancellationToken);

            var isValid = licence.Status == LicenceStatus.Active && (licence.ValidTo == null || licence.ValidTo.Value.Date >= DateTime.Today);
            var dto = new LicenceDocumentDto
            {
                LicenceId = licence.Id,
                Name = licence.Name,
                ServiceCode = licence.ServiceCode,
                LicenceNumber = licence.LicenceNumber,
                SubjectId = licence.SubjectId,
                SubjectNumber = licence.SubjectNumber,
                HolderUserId = licence.HolderUserId,
                IssuedOn = licence.IssuedOn,
                ValidFrom = licence.ValidFrom,
                ValidTo = licence.ValidTo,
                Status = licence.Status.ToString(),
                IsValid = isValid,
                DocumentView = licence.DocumentView,
                PageSize = settings?.DocumentPageSize ?? "A4",
                Landscape = settings?.DocumentLandscape ?? false,
                DocumentLabel = settings?.DocumentLabel ?? $"Download {licence.Name}",
                SnapshotJson = snapshot
            };
            var header = new DocumentHeader(licence.LicenceNumber, licence.Name, licence.IssuedOn, licence.ValidFrom, licence.ValidTo, licence.Status.ToString(), isValid, licence.Version, licence.EarlierNumber, licence.Values);
            await RenderTemplateAsync(dto, licence.TemplateCode, snapshot, header, null, cancellationToken);
            return Result<LicenceDocumentDto>.Succeed(dto);
        }

        /// <summary>An issued document (Admin → Licences → Documents).</summary>
        public async Task<Result<LicenceDocumentDto>> GetIssuedAsync(Guid documentId, string userId, bool isAdmin, CancellationToken cancellationToken = default)
        {
            var document = await _documents.GetDocumentAsync(documentId, cancellationToken);
            if (document == null)
                return Result<LicenceDocumentDto>.Fail("The document was not found.");
            var holderMay = document.HolderUserId == userId && document.ApplicantCanDownload;
            if (!isAdmin && !holderMay && !await IsOfficerAsync(document.SubjectId, userId, cancellationToken))
                return Result<LicenceDocumentDto>.Fail("The document was not found.");

            var snapshot = await _documents.GetSnapshotAsync(documentId, cancellationToken) ?? await _snapshots.BuildAsync(document.SubjectId, cancellationToken);
            var licence = document.LicenceId == null ? null : await _licensing.GetAsync(document.LicenceId.Value, cancellationToken);
            var dto = new LicenceDocumentDto
            {
                LicenceId = licence?.Id ?? Guid.Empty,
                DocumentId = document.Id,
                Name = document.Title,
                ServiceCode = document.ServiceCode,
                LicenceNumber = document.Number ?? string.Empty,
                SubjectId = document.SubjectId,
                SubjectNumber = document.SubjectNumber,
                HolderUserId = document.HolderUserId,
                IssuedOn = document.IssuedOn,
                ValidFrom = document.ValidFrom,
                ValidTo = document.ValidTo,
                Status = document.Status.ToString(),
                IsValid = document.IsValid,
                DocumentView = document.DocumentView,
                PageSize = document.PageSize ?? "A4",
                Landscape = document.Landscape,
                DocumentLabel = document.DownloadLabel,
                SnapshotJson = snapshot
            };
            var licenceHeader = licence == null ? null
                : new DocumentHeader(licence.LicenceNumber, licence.Name, licence.IssuedOn, licence.ValidFrom, licence.ValidTo, licence.Status.ToString(),
                    licence.Status == LicenceStatus.Active && (licence.ValidTo == null || licence.ValidTo.Value.Date >= DateTime.Today), licence.Version, licence.EarlierNumber, licence.Values);
            var header = new DocumentHeader(document.Number, document.Title, document.IssuedOn, document.ValidFrom, document.ValidTo, document.Status.ToString(), document.IsValid);
            await RenderTemplateAsync(dto, document.TemplateCode, snapshot, licenceHeader, header, cancellationToken);
            return Result<LicenceDocumentDto>.Succeed(dto);
        }

        /// <summary>
        /// The template editor's preview: the body (unsaved) with an application's details as they are now (by its
        /// number; none: empty answers), a sample number and today's dates. Administrators only (the controller).
        /// </summary>
        public async Task<Result<LicenceDocumentDto>> PreviewAsync(TemplatePreviewRequestDto request, CancellationToken cancellationToken = default)
        {
            var problem = DocumentTemplateEngine.Validate(request.Body ?? string.Empty);
            if (problem != null)
                return Result<LicenceDocumentDto>.Fail(problem);

            string? subjectId = null;
            if (!string.IsNullOrWhiteSpace(request.ApplicationNumber))
            {
                var number = request.ApplicationNumber.Trim();
                subjectId = await _dbContext.utblFormBuilderApplications.AsNoTracking()
                    .Where(a => a.ApplicationNumber == number || a.Id == number).Select(a => a.Id).FirstOrDefaultAsync(cancellationToken);
                if (subjectId == null)
                    return Result<LicenceDocumentDto>.Fail($"There is no application {number}.");
            }
            var snapshot = subjectId == null ? "{}" : await _snapshots.BuildAsync(subjectId, cancellationToken);
            var today = DateTime.Today;
            var title = string.IsNullOrWhiteSpace(request.Title) ? "Certificate" : request.Title.Trim();
            var header = new DocumentHeader("SAMPLE/2026-27/00001", title, DateTime.Now, today, today.AddYears(1).AddDays(-1), "Active", true);
            var dto = new LicenceDocumentDto
            {
                Name = title,
                LicenceNumber = header.Number!,
                IssuedOn = header.IssuedOn,
                ValidFrom = header.ValidFrom,
                ValidTo = header.ValidTo,
                Status = "Active",
                IsValid = true,
                SnapshotJson = snapshot
            };
            dto.RenderedHtml = await RenderAsync(request.Body ?? string.Empty, snapshot, header, header, preview: true, cancellationToken);
            dto.RenderedCss = request.Css;
            return Result<LicenceDocumentDto>.Succeed(dto);
        }

        // ------------------------------------------------------------------ rendering

        private async Task RenderTemplateAsync(LicenceDocumentDto dto, string? templateCode, string snapshot, DocumentHeader? licence, DocumentHeader? document,
            CancellationToken cancellationToken)
        {
            if (string.IsNullOrWhiteSpace(templateCode))
                return;
            // An issued document keeps printing with its template, also when the template is no longer offered
            var template = await _documents.GetTemplateAsync(templateCode, cancellationToken);
            if (template == null)
            {
                _logger.LogWarning("Template {Code} of {Name} {Number} not found: the standard layout is used", templateCode, dto.Name, dto.LicenceNumber);
                return;
            }
            try
            {
                dto.RenderedHtml = await RenderAsync(template.Body, snapshot, licence, document, preview: false, cancellationToken);
                dto.RenderedCss = template.Css;
                dto.DocumentView = null;
                if (!string.IsNullOrWhiteSpace(template.PageSize))
                    dto.PageSize = template.PageSize;
                dto.Landscape = template.Landscape || (string.IsNullOrWhiteSpace(template.PageSize) && dto.Landscape);
            }
            catch (DocumentTemplateException ex)
            {
                _logger.LogError("Template {Code} could not be rendered for {Number}: {Problem}", templateCode, dto.LicenceNumber, ex.Message);
                dto.RenderedHtml = null;
            }
        }

        private async Task<string> RenderAsync(string body, string snapshot, DocumentHeader? licence, DocumentHeader? document, bool preview, CancellationToken cancellationToken)
        {
            var model = DocumentModel.Build(snapshot, licence, document);
            // Only for templates that print them
            if (body.Contains("final_approval", StringComparison.Ordinal))
                await AddSignatureAsync(model, snapshot, licence?.Number ?? document?.Number, preview, cancellationToken);
            var rendered = DocumentTemplateEngine.Parse(body).Render(model);
            var html = rendered.Html.Replace(RenderedTemplate.ImagePlaceholder(-1), NoImage, StringComparison.Ordinal);
            for (var i = 0; i < rendered.ImagePaths.Count; i++)
                html = html.Replace(RenderedTemplate.ImagePlaceholder(i), await ImageDataAsync(rendered.ImagePaths[i], cancellationToken), StringComparison.Ordinal);
            return html;
        }

        /// <summary>The final approver's signature and stamp, as they were when the application was approved.</summary>
        private async Task AddSignatureAsync(JsonObject model, string snapshot, string? number, bool preview, CancellationToken cancellationToken)
        {
            string? signature = null, stamp = null;
            if (DocumentModel.FinalApprover(snapshot) is { } approver)
            {
                signature = await _signatures.GetForApprovalAsync(approver.UserId, UserSignatureKind.Signature, approver.On, cancellationToken);
                stamp = await _signatures.GetForApprovalAsync(approver.UserId, UserSignatureKind.Stamp, approver.On, cancellationToken);
                if (!preview && (signature == null || stamp == null))
                    _logger.LogWarning("{Number}: no image is uploaded for its approver {User}: {Missing}", number, approver.UserId,
                        signature != null ? "stamp" : stamp != null ? "signature" : "signature or stamp");
            }
            DocumentModel.SetSignature(model, signature ?? (preview ? SampleSignature : null), stamp ?? (preview ? SampleStamp : null));
        }

        private static string Sample(string shapes, int width, int height) => "data:image/svg+xml;base64," + Convert.ToBase64String(
            Encoding.UTF8.GetBytes($"<svg xmlns='http://www.w3.org/2000/svg' width='{width}' height='{height}' viewBox='0 0 {width} {height}' font-family='Arial'>{shapes}</svg>"));

        /// <summary>An uploaded image as a data URI (the PDF tool cannot sign in to fetch it); anything else: a blank image.</summary>
        private async Task<string> ImageDataAsync(string path, CancellationToken cancellationToken)
        {
            if (path.StartsWith("data:image/", StringComparison.OrdinalIgnoreCase))
                return path.Length <= MaxImageBytes * 4 / 3 ? path : NoImage;
            // A link to the file page (/Files/Serve?path=...) holds the stored path
            var query = path.IndexOf("path=", StringComparison.OrdinalIgnoreCase);
            if (query >= 0)
                path = Uri.UnescapeDataString(path[(query + 5)..].Split('&')[0]);

            var file = await _files.GetFileAsync(path);
            if (!file.IsSuccess || file.Data == null || !file.Data.ContentType.StartsWith("image/", StringComparison.OrdinalIgnoreCase))
                return NoImage;
            await using var stream = file.Data.FileStream;
            if (stream.CanSeek && stream.Length > MaxImageBytes)
                return NoImage;
            using var memory = new MemoryStream();
            await stream.CopyToAsync(memory, cancellationToken);
            return memory.Length > MaxImageBytes ? NoImage : $"data:{file.Data.ContentType};base64,{Convert.ToBase64String(memory.ToArray())}";
        }

        /// <summary>An officer who acted on the application, or can act on it now.</summary>
        private async Task<bool> IsOfficerAsync(string subjectId, string userId, CancellationToken cancellationToken)
        {
            if (string.IsNullOrEmpty(userId))
                return false;
            if ((await _workflow.GetTimelineAsync(subjectId, cancellationToken)).Any(e => e.ActorId == userId && e.ActorType != ATOGRegistration.Workflow.Models.Enums.WfActorType.Applicant))
                return true;
            return (await _workflow.GetActionableTaskAsync(subjectId, userId, cancellationToken)).Data is { CanAct: true };
        }
    }
}
