using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using ATOGRegistration.Licensing.Data;
using ATOGRegistration.Licensing.Interfaces;
using ATOGRegistration.Licensing.Models.Dtos;
using ATOGRegistration.Licensing.Models.Entities;
using ATOGRegistration.Licensing.Models.Enums;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace ATOGRegistration.Licensing.Services
{
    public class DocumentIssuingService : IDocumentIssuingService
    {
        private const int MaxPageSize = 100;
        private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);
        internal static JsonSerializerOptions JsonOptions => Json;

        /// <summary>What a template may not hold: scripts, frames and event handlers (the page is shown on this site).</summary>
        private static readonly Regex Unsafe = new(@"<\s*/?\s*(script|iframe|object|embed|base|meta|link)\b|javascript\s*:|vbscript\s*:|<[^>]*\son[a-z]+\s*=",
            RegexOptions.IgnoreCase | RegexOptions.Compiled);

        private readonly LicensingDbContext _db;
        private readonly ILogger<DocumentIssuingService> _logger;

        public DocumentIssuingService(LicensingDbContext db, ILogger<DocumentIssuingService> logger)
        {
            _db = db;
            _logger = logger;
        }

        // ------------------------------------------------------------------ templates

        public async Task<IReadOnlyList<DocumentTemplateDto>> ListTemplatesAsync(CancellationToken cancellationToken = default) =>
            (await _db.utblLicTemplates.AsNoTracking().OrderBy(t => t.Name).ToListAsync(cancellationToken)).Select(ToDto).ToList();

        public async Task<DocumentTemplateDto?> GetTemplateAsync(string code, CancellationToken cancellationToken = default)
        {
            var key = (code ?? string.Empty).Trim();
            var template = await _db.utblLicTemplates.AsNoTracking().FirstOrDefaultAsync(t => t.Code == key, cancellationToken);
            return template == null ? null : ToDto(template);
        }

        public Task<LicensingResult<DocumentTemplateDto>> SaveTemplateAsync(DocumentTemplateDto request, string userId, CancellationToken cancellationToken = default) =>
            RunAsync(async () =>
            {
                var code = (request.Code ?? string.Empty).Trim();
                var name = (request.Name ?? string.Empty).Trim();
                var body = request.Body ?? string.Empty;
                var css = string.IsNullOrWhiteSpace(request.Css) ? null : request.Css.Trim();
                var problem = !LicenceRules.IsValidCode(code) ? "The code is lower case letters, digits, - and _, e.g. ec-certificate."
                    : name.Length is 0 or > 200 ? "Enter the template's name."
                    : string.IsNullOrWhiteSpace(body) ? "Write the template."
                    : body.Length > 500_000 || (css?.Length ?? 0) > 100_000 ? "The template is too large."
                    : Unsafe.IsMatch(body) ? "Templates cannot hold scripts, frames or event handlers (onclick=…)."
                    : css != null && (css.Contains("</", StringComparison.Ordinal) || Unsafe.IsMatch(css) || css.Contains("expression(", StringComparison.OrdinalIgnoreCase))
                        ? "The styles cannot hold tags or scripts."
                    : !string.IsNullOrWhiteSpace(request.PageSize) && !LicenceRules.PageSizes.Contains(request.PageSize.Trim(), StringComparer.OrdinalIgnoreCase)
                        ? "The page size is A4, A3, A5, Letter or Legal."
                    : DocumentTemplateEngine.Validate(body);
                if (problem != null)
                    throw new LicensingException(LicensingErrorCode.Validation, problem);

                var template = await _db.utblLicTemplates.FirstOrDefaultAsync(t => request.Id != null ? t.Id == request.Id : t.Code == code, cancellationToken);
                if (template == null)
                {
                    if (request.Id != null)
                        throw new LicensingException(LicensingErrorCode.NotFound, "The template was not found.");
                    template = new utblLicTemplate { Code = code, CreatedById = userId, CreatedOn = DateTime.UtcNow };
                    _db.utblLicTemplates.Add(template);
                }
                else if (request.Id == null)
                {
                    throw new LicensingException(LicensingErrorCode.Conflict, $"A template with the code {code} exists already.");
                }
                else
                {
                    if (template.Code != code)
                        throw new LicensingException(LicensingErrorCode.Validation, "A template's code cannot change: services refer to it.");
                    template.LastModifiedById = userId;
                    template.LastModifiedOn = DateTime.UtcNow;
                }

                template.Name = name;
                template.Body = body;
                template.Css = css;
                template.PageSize = string.IsNullOrWhiteSpace(request.PageSize) ? null
                    : LicenceRules.PageSizes.First(p => string.Equals(p, request.PageSize.Trim(), StringComparison.OrdinalIgnoreCase));
                template.Landscape = request.Landscape;
                template.IsActive = request.IsActive;
                await _db.SaveChangesAsync(cancellationToken);
                return ToDto(template);
            });

        // ------------------------------------------------------------------ document types

        public async Task<IReadOnlyList<DocumentTypeDto>> ListDocumentTypesAsync(string? serviceCode = null, CancellationToken cancellationToken = default)
        {
            var types = _db.utblLicDocumentTypes.AsNoTracking();
            if (!string.IsNullOrWhiteSpace(serviceCode))
                types = types.Where(t => t.ServiceCode == serviceCode);
            return (await types.OrderBy(t => t.ServiceCode).ThenBy(t => t.SortOrder).ThenBy(t => t.Name).ToListAsync(cancellationToken)).Select(ToDto).ToList();
        }

        public Task<LicensingResult<DocumentTypeDto>> SaveDocumentTypeAsync(DocumentTypeDto request, string userId, CancellationToken cancellationToken = default) =>
            RunAsync(async () =>
            {
                var serviceCode = (request.ServiceCode ?? string.Empty).Trim();
                var key = (request.Key ?? string.Empty).Trim();
                var name = (request.Name ?? string.Empty).Trim();
                var pattern = (request.NumberPattern ?? string.Empty).Trim();
                var variants = (request.Variants ?? new()).Where(v => !string.IsNullOrWhiteSpace(v.Field)).ToList();
                var withLicence = request.Numbering == DocumentNumbering.LicenceNumber || request.ValidityKind == LicenceValidityKind.SameAsLicence;
                var problem = serviceCode.Length is 0 or > 50 ? "Choose the application type."
                    : !LicenceRules.IsValidCode(key) ? "The key is lower case letters, digits, - and _, e.g. id-card."
                    : name.Length is 0 or > 200 ? "Enter what the document is called, e.g. Identity card."
                    : !Enum.IsDefined(request.IssueOn) ? "Choose when it is issued."
                    : request.IssueOn == LicenceIssueOn.FeePaid && (string.IsNullOrWhiteSpace(request.IssueFeePurpose) || request.IssueFeePurpose.Trim().Length > 50)
                        ? "Enter the payment purpose of the fee whose payment issues it."
                    : request.IssueOn == LicenceIssueOn.Action && (string.IsNullOrWhiteSpace(request.IssueActionKey) || request.IssueActionKey.Trim().Length > 100)
                        ? "Enter the key of the workflow button that issues it."
                    : !Enum.IsDefined(request.Numbering) ? "Choose how it is numbered."
                    : request.Numbering == DocumentNumbering.Own && !LicenceRules.IsValidPattern(pattern)
                        ? "The number pattern needs {seq} and may use {year}, {fy} and {service}, e.g. IDC/{fy}/{seq:5}."
                    : request.ValidityKind is LicenceValidityKind.SameAsLicence or LicenceValidityKind.FromAnswers ? null
                    : LicenceRules.ValidityProblem(request.ValidityKind, request.DurationValue, request.DurationUnit, request.FixedEndMonth, request.FixedEndDay, request.ShortPeriodDays);
                problem ??= LicenceRules.AnswerValidityProblem(request.ValidityKind, request.ValidToField, request.DurationField, request.DurationUnit,
                    request.ValidityRules, request.MaxValidDays, request.ValidFromField, request.ValidToField, request.DurationField);
                problem ??= withLicence && request.IssueOn != LicenceIssueOn.WithLicence
                        ? "A document with the licence's number or validity is issued with the licence: choose \"With the licence\"."
                    : request.Condition != null && !string.IsNullOrWhiteSpace(request.Condition.Field) && request.Condition.Field.Trim().Length > 200
                        ? "The condition's question is too long."
                    : variants.Count > 20 ? "At most 20 variants."
                    : variants.Any(v => string.IsNullOrWhiteSpace(v.Name) && string.IsNullOrWhiteSpace(v.TemplateCode) && string.IsNullOrWhiteSpace(v.DocumentView))
                        ? "Each variant gives a title, a template or a view."
                    : (request.DownloadLabel?.Trim().Length ?? 0) > 100 ? "The download button's text is at most 100 characters."
                    : !string.IsNullOrWhiteSpace(request.PageSize) && !LicenceRules.PageSizes.Contains(request.PageSize.Trim(), StringComparer.OrdinalIgnoreCase)
                        ? "The page size is A4, A3, A5, Letter or Legal."
                    : null;
                problem ??= await LayoutProblemAsync(_db, request.TemplateCode, request.DocumentView, variants, cancellationToken);
                if (problem != null)
                    throw new LicensingException(LicensingErrorCode.Validation, problem);

                var type = request.Id != null
                    ? await _db.utblLicDocumentTypes.FirstOrDefaultAsync(t => t.Id == request.Id, cancellationToken)
                        ?? throw new LicensingException(LicensingErrorCode.NotFound, "The document was not found.")
                    : null;
                if (type == null)
                {
                    if (await _db.utblLicDocumentTypes.AnyAsync(t => t.ServiceCode == serviceCode && t.Key == key, cancellationToken))
                        throw new LicensingException(LicensingErrorCode.Conflict, $"This application type has a document with the key {key} already.");
                    type = new utblLicDocumentType { ServiceCode = serviceCode, Key = key, CreatedById = userId, CreatedOn = DateTime.UtcNow };
                    _db.utblLicDocumentTypes.Add(type);
                }
                else
                {
                    if (type.ServiceCode != serviceCode || type.Key != key)
                        throw new LicensingException(LicensingErrorCode.Validation, "A document's application type and key cannot change: issued documents refer to them.");
                    type.LastModifiedById = userId;
                    type.LastModifiedOn = DateTime.UtcNow;
                }

                type.Name = name;
                type.SortOrder = request.SortOrder;
                type.IssueOn = request.IssueOn;
                type.IssueFeePurpose = request.IssueOn == LicenceIssueOn.FeePaid ? request.IssueFeePurpose!.Trim().ToLowerInvariant() : null;
                type.IssueActionKey = request.IssueOn == LicenceIssueOn.Action ? request.IssueActionKey!.Trim() : null;
                type.ConditionJson = request.Condition == null || string.IsNullOrWhiteSpace(request.Condition.Field) ? null : JsonSerializer.Serialize(Clean(request.Condition), Json);
                type.Numbering = request.Numbering;
                type.NumberPattern = request.Numbering == DocumentNumbering.Own ? pattern : null;
                type.ValidityKind = request.ValidityKind;
                var usesPeriod = request.ValidityKind is LicenceValidityKind.Duration or LicenceValidityKind.FromAnswers;
                type.DurationValue = usesPeriod ? request.DurationValue : null;
                type.DurationUnit = usesPeriod ? request.DurationUnit : null;
                var ownValidity = request.ValidityKind is not (LicenceValidityKind.None or LicenceValidityKind.SameAsLicence);
                type.ValidFromField = ownValidity ? Blank(request.ValidFromField) : null;
                type.ValidToField = request.ValidityKind == LicenceValidityKind.FromAnswers ? Blank(request.ValidToField) : null;
                type.DurationField = request.ValidityKind == LicenceValidityKind.FromAnswers ? Blank(request.DurationField) : null;
                type.ValidityRulesJson = ownValidity ? LicenceRules.WriteValidityRules(request.ValidityRules) : null;
                type.MaxValidDays = ownValidity ? request.MaxValidDays : null;
                type.FixedEndMonth = request.ValidityKind == LicenceValidityKind.FixedDate ? request.FixedEndMonth : null;
                type.FixedEndDay = request.ValidityKind == LicenceValidityKind.FixedDate ? request.FixedEndDay : null;
                type.ShortPeriodDays = request.ValidityKind == LicenceValidityKind.FixedDate ? request.ShortPeriodDays : null;
                type.TemplateCode = string.IsNullOrWhiteSpace(request.TemplateCode) ? null : request.TemplateCode.Trim();
                type.DocumentView = string.IsNullOrWhiteSpace(request.DocumentView) ? null : request.DocumentView.Trim();
                type.VariantsJson = variants.Count == 0 ? null : JsonSerializer.Serialize(variants.Select(Clean).ToList(), Json);
                type.PageSize = string.IsNullOrWhiteSpace(request.PageSize) ? null
                    : LicenceRules.PageSizes.First(p => string.Equals(p, request.PageSize.Trim(), StringComparison.OrdinalIgnoreCase));
                type.Landscape = request.Landscape;
                type.DownloadLabel = string.IsNullOrWhiteSpace(request.DownloadLabel) ? null : request.DownloadLabel.Trim();
                type.ApplicantCanDownload = request.ApplicantCanDownload;
                type.IsActive = request.IsActive;
                await _db.SaveChangesAsync(cancellationToken);
                return ToDto(type);
            });

        /// <summary>A template (known) or a view (valid), not both; the same for each variant. Shared with the licence rules.</summary>
        internal static async Task<string?> LayoutProblemAsync(LicensingDbContext db, string? templateCode, string? view, IReadOnlyList<DocumentVariant> variants, CancellationToken cancellationToken)
        {
            var layouts = variants.Select(v => (TemplateCode: v.TemplateCode, DocumentView: v.DocumentView)).Prepend((TemplateCode: templateCode, DocumentView: view)).ToList();
            if (layouts.Any(l => !string.IsNullOrWhiteSpace(l.TemplateCode) && !string.IsNullOrWhiteSpace(l.DocumentView)))
                return "Choose a template or a view, not both.";
            if (layouts.Any(l => !LicenceRules.IsValidDocumentView(l.DocumentView)))
                return "A document view is a Razor view of this site, e.g. ~/Views/Certificates/_pvTradeLicence.cshtml.";
            var codes = layouts.Select(l => l.TemplateCode?.Trim()).Where(c => !string.IsNullOrEmpty(c)).Distinct().ToList();
            if (codes.Count == 0)
                return null;
            var known = await db.utblLicTemplates.AsNoTracking().Where(t => codes.Contains(t.Code)).Select(t => t.Code).ToListAsync(cancellationToken);
            var missing = codes.Except(known).FirstOrDefault();
            return missing == null ? null : $"There is no template with the code {missing}.";
        }

        // ------------------------------------------------------------------ issuing

        public Task<LicensingResult<IReadOnlyList<IssuedDocumentDto>>> IssueDueAsync(IssueDocumentsRequest request, string? actorId, CancellationToken cancellationToken = default) =>
            RunAsync<IReadOnlyList<IssuedDocumentDto>>(async () =>
            {
                var subjectId = (request.SubjectId ?? string.Empty).Trim();
                if (subjectId.Length == 0 || string.IsNullOrWhiteSpace(request.HolderUserId))
                    throw new LicensingException(LicensingErrorCode.Validation, "Say which application and holder the documents are for.");

                var due = (await _db.utblLicDocumentTypes.AsNoTracking()
                        .Where(t => t.ServiceCode == request.ServiceCode && t.IsActive && request.Moments.Contains(t.IssueOn))
                        .OrderBy(t => t.SortOrder).ThenBy(t => t.Name)
                        .ToListAsync(cancellationToken))
                    .Where(t => t.IssueOn != LicenceIssueOn.FeePaid || string.Equals(t.IssueFeePurpose, request.FeePurpose?.Trim(), StringComparison.OrdinalIgnoreCase))
                    .Where(t => t.IssueOn != LicenceIssueOn.Action || string.Equals(t.IssueActionKey, request.ActionKey?.Trim(), StringComparison.Ordinal))
                    .ToList();
                if (due.Count == 0)
                    return Array.Empty<IssuedDocumentDto>();

                var issuedKeys = await _db.utblLicDocuments.AsNoTracking().Where(d => d.SubjectId == subjectId).Select(d => d.DocumentKey).ToListAsync(cancellationToken);
                var licence = await _db.utblLicLicences.AsNoTracking().FirstOrDefaultAsync(l => l.SubjectId == subjectId, cancellationToken);
                var model = DocumentModel.Build(request.SnapshotJson, null, null);
                var issuedOn = request.IssuedOn ?? DateTime.Now;
                var issued = new List<utblLicDocument>();

                foreach (var type in due.Where(t => !issuedKeys.Contains(t.Key)))
                {
                    if (!DocumentModel.Holds(Read<DocumentRule>(type.ConditionJson), model))
                        continue;
                    var needsLicence = type.Numbering == DocumentNumbering.LicenceNumber || type.ValidityKind == LicenceValidityKind.SameAsLicence;
                    if (needsLicence && licence == null)
                    {
                        _logger.LogWarning("{Document} of {Subject} not issued: it goes with the licence, which is not recorded", type.Name, subjectId);
                        continue;
                    }

                    var variant = DocumentModel.Choose(Read<List<DocumentVariant>>(type.VariantsJson), model);
                    var document = new utblLicDocument
                    {
                        ServiceCode = type.ServiceCode,
                        DocumentKey = type.Key,
                        SubjectId = subjectId,
                        SubjectNumber = Trim(request.SubjectNumber, 100),
                        HolderUserId = request.HolderUserId.Trim(),
                        LicenceId = licence?.Id,
                        Title = Trim(variant?.Name?.Trim(), 200) ?? type.Name,
                        TemplateCode = variant != null && (variant.TemplateCode != null || variant.DocumentView != null) ? Blank(variant.TemplateCode) : type.TemplateCode,
                        DocumentView = variant != null && (variant.TemplateCode != null || variant.DocumentView != null) ? Blank(variant.DocumentView) : type.DocumentView,
                        IssuedOn = issuedOn,
                        IssuedById = actorId,
                        SnapshotJson = string.IsNullOrWhiteSpace(request.SnapshotJson) ? null : request.SnapshotJson
                    };
                    if (type.ValidityKind == LicenceValidityKind.SameAsLicence)
                        (document.ValidFrom, document.ValidTo) = (licence!.ValidFrom, licence.ValidTo);
                    else
                        (document.ValidFrom, document.ValidTo) = LicenceRules.Validity(type, model, issuedOn);
                    document.Number = type.Numbering switch
                    {
                        DocumentNumbering.LicenceNumber => licence!.LicenceNumber,
                        DocumentNumbering.Own => await LicensingService.NextNumberAsync(_db, $"{type.ServiceCode}#{type.Key}", type.ServiceCode, type.NumberPattern!, issuedOn,
                            number => _db.utblLicDocuments.AnyAsync(d => d.ServiceCode == type.ServiceCode && d.DocumentKey == type.Key && d.Number == number, cancellationToken),
                            cancellationToken),
                        _ => null
                    };

                    _db.utblLicDocuments.Add(document);
                    try
                    {
                        await _db.SaveChangesAsync(cancellationToken);
                        issued.Add(document);
                        _logger.LogInformation("{Document} {Number} issued for {Subject}", document.Title, document.Number ?? "(no number)", subjectId);
                    }
                    catch (DbUpdateException)
                    {
                        // Issued at the same moment from elsewhere: that one stands
                        _db.Entry(document).State = EntityState.Detached;
                    }
                }
                return await ToDtosAsync(issued, cancellationToken);
            });

        // ------------------------------------------------------------------ reading

        public async Task<IssuedDocumentDto?> GetDocumentAsync(Guid documentId, CancellationToken cancellationToken = default)
        {
            var document = await _db.utblLicDocuments.AsNoTracking().FirstOrDefaultAsync(d => d.Id == documentId, cancellationToken);
            return document == null ? null : (await ToDtosAsync(new[] { document }, cancellationToken))[0];
        }

        public async Task<string?> GetSnapshotAsync(Guid documentId, CancellationToken cancellationToken = default) =>
            await _db.utblLicDocuments.AsNoTracking().Where(d => d.Id == documentId).Select(d => d.SnapshotJson).FirstOrDefaultAsync(cancellationToken);

        public async Task<IReadOnlyList<IssuedDocumentDto>> ListForSubjectsAsync(IReadOnlyCollection<string> subjectIds, CancellationToken cancellationToken = default)
        {
            var ids = subjectIds.Where(id => !string.IsNullOrWhiteSpace(id)).Distinct().ToList();
            if (ids.Count == 0)
                return Array.Empty<IssuedDocumentDto>();
            var documents = await _db.utblLicDocuments.AsNoTracking().Where(d => ids.Contains(d.SubjectId)).ToListAsync(cancellationToken);
            return (await ToDtosAsync(documents, cancellationToken)).OrderBy(d => d.SubjectId).ThenBy(d => d.SortOrder).ThenBy(d => d.Title).ToList();
        }

        public async Task<IssuedDocumentDto?> GetByNumberAsync(string number, CancellationToken cancellationToken = default)
        {
            var key = (number ?? string.Empty).Trim();
            if (key.Length is 0 or > 100)
                return null;
            // Only numbers of its own: a document numbered like its licence is verified with the licence
            var document = await _db.utblLicDocuments.AsNoTracking()
                .Where(d => d.Number == key && (d.LicenceId == null || !_db.utblLicLicences.Any(l => l.Id == d.LicenceId && l.LicenceNumber == key)))
                .OrderByDescending(d => d.IssuedOn)
                .FirstOrDefaultAsync(cancellationToken);
            return document == null ? null : (await ToDtosAsync(new[] { document }, cancellationToken))[0];
        }

        public async Task<DocumentPage> ListAsync(DocumentQuery query, CancellationToken cancellationToken = default)
        {
            var pageSize = Math.Clamp(query.PageSize, 1, MaxPageSize);
            var page = Math.Max(1, query.Page);
            var documents = _db.utblLicDocuments.AsNoTracking();
            if (!string.IsNullOrWhiteSpace(query.ServiceCode))
                documents = documents.Where(d => d.ServiceCode == query.ServiceCode);
            if (!string.IsNullOrWhiteSpace(query.Search))
            {
                var term = query.Search.Trim();
                documents = documents.Where(d => (d.Number != null && d.Number.Contains(term)) || (d.SubjectNumber != null && d.SubjectNumber.Contains(term)) || d.Title.Contains(term));
            }
            var total = await documents.CountAsync(cancellationToken);
            var items = await documents.OrderByDescending(d => d.IssuedOn).Skip((page - 1) * pageSize).Take(pageSize).ToListAsync(cancellationToken);
            return new DocumentPage { Items = (await ToDtosAsync(items, cancellationToken)).ToList(), Total = total, Page = page, PageSize = pageSize };
        }

        public Task<LicensingResult<IssuedDocumentDto>> RevokeAsync(Guid documentId, string reason, string userId, CancellationToken cancellationToken = default) =>
            RunAsync(async () =>
            {
                if (string.IsNullOrWhiteSpace(reason))
                    throw new LicensingException(LicensingErrorCode.Validation, "Give the reason for revoking the document.");
                var document = await _db.utblLicDocuments.FirstOrDefaultAsync(d => d.Id == documentId, cancellationToken)
                    ?? throw new LicensingException(LicensingErrorCode.NotFound, "The document was not found.");
                if (document.Status != LicenceStatus.Active)
                    throw new LicensingException(LicensingErrorCode.InvalidState, "Only an active document can be revoked.");
                document.Status = LicenceStatus.Revoked;
                document.RevokedReason = Trim(reason.Trim(), 500);
                await _db.SaveChangesAsync(cancellationToken);
                _logger.LogInformation("Document {Number} ({Title}) revoked by {User}", document.Number, document.Title, userId);
                return (await ToDtosAsync(new[] { document }, cancellationToken))[0];
            });

        // ------------------------------------------------------------------ helpers

        private async Task<IReadOnlyList<IssuedDocumentDto>> ToDtosAsync(IReadOnlyCollection<utblLicDocument> documents, CancellationToken cancellationToken)
        {
            if (documents.Count == 0)
                return Array.Empty<IssuedDocumentDto>();
            var services = documents.Select(d => d.ServiceCode).Distinct().ToList();
            var types = (await _db.utblLicDocumentTypes.AsNoTracking().Where(t => services.Contains(t.ServiceCode)).ToListAsync(cancellationToken))
                .ToDictionary(t => (t.ServiceCode, t.Key));
            var licenceIds = documents.Where(d => d.LicenceId != null).Select(d => d.LicenceId!.Value).Distinct().ToList();
            var revoked = licenceIds.Count == 0 ? new HashSet<Guid>()
                : (await _db.utblLicLicences.AsNoTracking().Where(l => licenceIds.Contains(l.Id) && l.Status == LicenceStatus.Revoked).Select(l => l.Id).ToListAsync(cancellationToken)).ToHashSet();
            var today = DateTime.Today;

            return documents.Select(d =>
            {
                var type = types.GetValueOrDefault((d.ServiceCode, d.DocumentKey));
                return new IssuedDocumentDto
                {
                    Id = d.Id,
                    ServiceCode = d.ServiceCode,
                    DocumentKey = d.DocumentKey,
                    SubjectId = d.SubjectId,
                    SubjectNumber = d.SubjectNumber,
                    HolderUserId = d.HolderUserId,
                    LicenceId = d.LicenceId,
                    Number = d.Number,
                    Title = d.Title,
                    TemplateCode = d.TemplateCode,
                    DocumentView = d.DocumentView,
                    IssuedOn = d.IssuedOn,
                    ValidFrom = d.ValidFrom,
                    ValidTo = d.ValidTo,
                    Status = d.Status,
                    RevokedReason = d.RevokedReason,
                    IsValid = d.Status == LicenceStatus.Active && (d.ValidTo == null || d.ValidTo.Value.Date >= today)
                        && (d.LicenceId == null || !revoked.Contains(d.LicenceId.Value)),
                    DownloadLabel = type?.DownloadLabel ?? $"Download {d.Title}",
                    ApplicantCanDownload = type?.ApplicantCanDownload ?? true,
                    PageSize = type?.PageSize,
                    Landscape = type?.Landscape ?? false,
                    SortOrder = type?.SortOrder ?? 0
                };
            }).ToList();
        }

        private static DocumentTemplateDto ToDto(utblLicTemplate t) => new()
        {
            Id = t.Id,
            Code = t.Code,
            Name = t.Name,
            Body = t.Body,
            Css = t.Css,
            PageSize = t.PageSize,
            Landscape = t.Landscape,
            IsActive = t.IsActive,
            LastModifiedOn = t.LastModifiedOn ?? t.CreatedOn
        };

        private static DocumentTypeDto ToDto(utblLicDocumentType t) => new()
        {
            Id = t.Id,
            ServiceCode = t.ServiceCode,
            Key = t.Key,
            Name = t.Name,
            SortOrder = t.SortOrder,
            IssueOn = t.IssueOn,
            IssueFeePurpose = t.IssueFeePurpose,
            IssueActionKey = t.IssueActionKey,
            Condition = Read<DocumentRule>(t.ConditionJson),
            Numbering = t.Numbering,
            NumberPattern = t.NumberPattern,
            ValidityKind = t.ValidityKind,
            DurationValue = t.DurationValue,
            DurationUnit = t.DurationUnit,
            FixedEndMonth = t.FixedEndMonth,
            FixedEndDay = t.FixedEndDay,
            ShortPeriodDays = t.ShortPeriodDays,
            ValidFromField = t.ValidFromField,
            ValidToField = t.ValidToField,
            DurationField = t.DurationField,
            ValidityRules = Read<List<ValidityRule>>(t.ValidityRulesJson) ?? new(),
            MaxValidDays = t.MaxValidDays,
            TemplateCode = t.TemplateCode,
            DocumentView = t.DocumentView,
            Variants = Read<List<DocumentVariant>>(t.VariantsJson) ?? new(),
            PageSize = t.PageSize,
            Landscape = t.Landscape,
            DownloadLabel = t.DownloadLabel,
            ApplicantCanDownload = t.ApplicantCanDownload,
            IsActive = t.IsActive
        };

        internal static T? Read<T>(string? json) where T : class
        {
            if (string.IsNullOrWhiteSpace(json))
                return null;
            try
            {
                return JsonSerializer.Deserialize<T>(json, Json);
            }
            catch (JsonException)
            {
                return null;
            }
        }

        internal static string? WriteVariants(IReadOnlyList<DocumentVariant>? variants)
        {
            var list = (variants ?? Array.Empty<DocumentVariant>()).Where(v => !string.IsNullOrWhiteSpace(v.Field)).Select(Clean).ToList();
            return list.Count == 0 ? null : JsonSerializer.Serialize(list, Json);
        }

        private static DocumentRule Clean(DocumentRule rule) => new()
        {
            Field = rule.Field.Trim(),
            Values = rule.Values.Where(v => !string.IsNullOrWhiteSpace(v)).Select(v => v.Trim()).Distinct().ToList(),
            Not = rule.Not
        };

        private static DocumentVariant Clean(DocumentVariant variant) => new()
        {
            Field = variant.Field.Trim(),
            Values = variant.Values.Where(v => !string.IsNullOrWhiteSpace(v)).Select(v => v.Trim()).Distinct().ToList(),
            Not = variant.Not,
            Name = Blank(variant.Name),
            TemplateCode = Blank(variant.TemplateCode),
            DocumentView = Blank(variant.DocumentView)
        };

        private static string? Blank(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();

        private static string? Trim(string? value, int max) =>
            string.IsNullOrWhiteSpace(value) ? null : value.Length > max ? value[..max] : value;

        private static async Task<LicensingResult<T>> RunAsync<T>(Func<Task<T>> action)
        {
            try
            {
                return LicensingResult<T>.Ok(await action());
            }
            catch (LicensingException ex)
            {
                return LicensingResult<T>.Fail(ex.Code, ex.Message);
            }
        }
    }
}
