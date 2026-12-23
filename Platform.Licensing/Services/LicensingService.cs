using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Platform.Licensing.Data;
using Platform.Licensing.Interfaces;
using Platform.Licensing.Models.Dtos;
using Platform.Licensing.Models.Entities;
using Platform.Licensing.Models.Enums;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace Platform.Licensing.Services
{
    public class LicensingService : ILicensingService
    {
        private const int MaxPageSize = 100;

        private readonly LicensingDbContext _db;
        private readonly ILogger<LicensingService> _logger;

        public LicensingService(LicensingDbContext db, ILogger<LicensingService> logger)
        {
            _db = db;
            _logger = logger;
        }

        /// <summary>Calendar dates are the server's local days (validity is in days, not instants).</summary>
        internal static Func<DateTime> Today { get; set; } = () => DateTime.Today;

        // ------------------------------------------------------------------ settings

        public async Task<IReadOnlyList<LicenceSettingsDto>> ListSettingsAsync(CancellationToken cancellationToken = default) =>
            (await _db.utblLicSettings.AsNoTracking().OrderBy(s => s.ServiceCode).ToListAsync(cancellationToken)).Select(ToDto).ToList();

        public async Task<LicenceSettingsDto?> GetSettingsAsync(string serviceCode, CancellationToken cancellationToken = default)
        {
            var settings = await _db.utblLicSettings.AsNoTracking().FirstOrDefaultAsync(s => s.ServiceCode == serviceCode, cancellationToken);
            return settings == null ? null : ToDto(settings);
        }

        public Task<LicensingResult<LicenceSettingsDto>> SaveSettingsAsync(LicenceSettingsDto request, string userId, CancellationToken cancellationToken = default) =>
            RunAsync(async () =>
            {
                var serviceCode = (request.ServiceCode ?? string.Empty).Trim();
                var name = (request.Name ?? string.Empty).Trim();
                var pattern = (request.NumberPattern ?? string.Empty).Trim();
                var problem = serviceCode.Length is 0 or > 50 ? "Choose the application type."
                    : name.Length is 0 or > 200 ? "Enter what it is called, e.g. Trade licence."
                    : !Enum.IsDefined(request.IssueOn) ? "Choose when it is recorded."
                    : !LicenceRules.IsValidPattern(pattern) ? "The number pattern needs {seq} and may use {year}, {fy} and {service}, e.g. TL/{fy}/{seq:5}."
                    : !Enum.IsDefined(request.ValidityKind) ? "Choose how long it is valid."
                    : request.ValidityKind == LicenceValidityKind.Duration && (request.DurationValue is not (> 0 and <= 1000) || request.DurationUnit == null || !Enum.IsDefined(request.DurationUnit.Value))
                        ? "Enter how long it is valid, e.g. 1 year."
                    : request.ValidityKind == LicenceValidityKind.FixedDate && !ValidDayOfYear(request.FixedEndMonth, request.FixedEndDay)
                        ? "Enter the day it ends every year, e.g. 31 March."
                    : LicenceRules.AnswerValidityProblem(request.ValidityKind, request.ValidToField, request.DurationField, request.DurationUnit,
                        request.ValidityRules, request.MaxValidDays, request.ValidFromField, request.ValidToField, request.DurationField) is { } validity ? validity
                    : request.ExtensionsAllowed && request.ValidityKind == LicenceValidityKind.None ? "A licence that does not expire cannot be extended."
                    : request.ExtensionsAllowed && string.IsNullOrWhiteSpace(request.ExtensionToField) && string.IsNullOrWhiteSpace(request.ExtensionDaysField)
                        ? "Name the question with the date it is extended to, or the one with the days asked for."
                    : request.ExtensionMaxDays is not null and (< 1 or > 36_600) || request.ExtensionMaxCount is not null and (< 1 or > 100)
                        ? "The longest extension is 1 to 36600 days, and at most 100 extensions."
                    : new[] { request.ExtensionToField, request.ExtensionDaysField, request.ExtensionMaxField }.Any(f => (f?.Trim().Length ?? 0) > 100) || (request.ExtensionFields?.Length ?? 0) > 2000
                        ? "Question names are at most 100 characters."
                    : request.ShortPeriodDays is < 0 or > 366 || request.RenewalOpensDaysBefore is < 0 or > 366 || request.GraceDays is < 0 or > 3660
                        ? "Days must be between 0 and 366 (grace period: up to 10 years)."
                    : request.RenewalOpensMonthsBefore is < 0 or > 36 || request.GraceMonths is < 0 or > 120
                        ? "Months before expiry are 0 to 36, months of grace 0 to 120."
                    : request.RenewalOpensOnDay is < 1 or > 31 || request.GraceEndsOnDay is < 1 or > 31 ? "A day of the month is 1 to 31."
                    : !Enum.IsDefined(request.RenewalStart) ? "Choose where a renewed licence's validity starts."
                    : !Enum.IsDefined(request.RenewalMode) ? "Choose how the holder renews."
                    : request.RenewalMode == LicenceRenewalMode.RenewalForm && !Guid.TryParse(request.RenewalFormId, out _)
                        ? "Choose the renewal form."
                    : request.RenewalMode == LicenceRenewalMode.PaymentOnly && (string.IsNullOrWhiteSpace(request.RenewalFeePurpose) || request.RenewalFeePurpose.Trim().Length > 50)
                        ? "Enter the payment purpose of the renewal fee, e.g. renewal."
                    : (request.ReminderDays?.Length ?? 0) > 100 ? "Enter at most a few reminder days, e.g. 30,7,1."
                    : request.IssueOn == LicenceIssueOn.FeePaid && (string.IsNullOrWhiteSpace(request.IssueFeePurpose) || request.IssueFeePurpose.Trim().Length > 50)
                        ? "Enter the payment purpose of the fee whose payment records it, e.g. licence-fee."
                    : request.IssueOn == LicenceIssueOn.WithLicence ? "Choose when the licence is recorded."
                    : request.IssueOn == LicenceIssueOn.Action && (string.IsNullOrWhiteSpace(request.IssueActionKey) || request.IssueActionKey.Trim().Length > 100)
                        ? "Enter the key of the workflow button that records it."
                    : request.ValidityKind == LicenceValidityKind.SameAsLicence ? "Choose how long it is valid."
                    : (request.Variants?.Count ?? 0) > 20 ? "At most 20 variants."
                    : (request.Variants ?? new()).Any(v => !string.IsNullOrWhiteSpace(v.Field) && string.IsNullOrWhiteSpace(v.Name)
                        && string.IsNullOrWhiteSpace(v.TemplateCode) && string.IsNullOrWhiteSpace(v.DocumentView))
                        ? "Each variant gives a title, a template or a view."
                    : !string.IsNullOrWhiteSpace(request.DocumentPageSize) && !LicenceRules.PageSizes.Contains(request.DocumentPageSize.Trim(), StringComparer.OrdinalIgnoreCase)
                        ? "The page size is A4, A3, A5, Letter or Legal."
                    : (request.DocumentLabel?.Trim().Length ?? 0) > 100 ? "The download button's text is at most 100 characters."
                    : (request.RenewalEditableFields?.Length ?? 0) > 2000 || (request.AmendmentFields?.Length ?? 0) > 2000 ? "List at most a few questions (2000 characters)."
                    : (request.ExistingNumberField?.Trim().Length ?? 0) > 100 ? "The question with the earlier licence number is a question's name."
                    : (request.ExternalRenewalEvidenceField?.Trim().Length ?? 0) > 100 ? "The external renewal evidence question is a question's name (at most 100 characters)."
                    : !Enum.IsDefined(request.RenewalNumbering) || !Enum.IsDefined(request.EarlierNumbering) || !Enum.IsDefined(request.MigratedNumbering)
                        ? "Choose how renewed and earlier licences are numbered."
                    : UsesReformat(request) && !LicenceRules.IsValidReformatPattern(request.ReformatPattern?.Trim())
                        ? "To rewrite earlier numbers, give the new number's pattern with {old} or {oldseq} (and {year}, {fy}, {service}), e.g. TL/{fy}/{oldseq}."
                    : LicenceRules.SerialPatternProblem(request.OldSerialPattern) is { } serial ? serial
                    : request.EarlierMustMatchRecords && string.IsNullOrWhiteSpace(request.ExistingNumberField)
                        ? "Name the question with the earlier licence number before requiring it to be in the records."
                    : CarriedValuesProblem(request.CarriedValues) is { } carriedProblem ? carriedProblem
                    : AmendmentTypesProblem(request) is { } typesProblem ? typesProblem
                    : null;
                problem ??= await DocumentIssuingService.LayoutProblemAsync(_db, request.TemplateCode, request.DocumentView,
                    (request.Variants ?? new()).Where(v => !string.IsNullOrWhiteSpace(v.Field)).ToList(), cancellationToken);
                if (problem != null)
                    throw new LicensingException(LicensingErrorCode.Validation, problem);

                var settings = await _db.utblLicSettings.FirstOrDefaultAsync(s => s.ServiceCode == serviceCode, cancellationToken);
                if (settings != null && request.Id != null && settings.Id != request.Id)
                    throw new LicensingException(LicensingErrorCode.Conflict, "This application type already has licence rules.");
                if (settings == null)
                {
                    settings = new utblLicSettings { ServiceCode = serviceCode, CreatedById = userId, CreatedOn = DateTime.UtcNow };
                    _db.utblLicSettings.Add(settings);
                }
                else
                {
                    settings.LastModifiedById = userId;
                    settings.LastModifiedOn = DateTime.UtcNow;
                }

                settings.Name = name;
                settings.IssueOn = request.IssueOn;
                settings.NumberPattern = pattern;
                settings.ValidityKind = request.ValidityKind;
                var usesPeriod = request.ValidityKind is LicenceValidityKind.Duration or LicenceValidityKind.FromAnswers;
                settings.DurationValue = usesPeriod ? request.DurationValue : null;
                settings.DurationUnit = usesPeriod ? request.DurationUnit : null;
                var fromAnswers = request.ValidityKind == LicenceValidityKind.FromAnswers;
                settings.ValidFromField = Blank(request.ValidFromField);
                settings.ValidToField = fromAnswers ? Blank(request.ValidToField) : null;
                settings.DurationField = fromAnswers ? Blank(request.DurationField) : null;
                settings.ValidityRulesJson = request.ValidityKind == LicenceValidityKind.None ? null : LicenceRules.WriteValidityRules(request.ValidityRules);
                settings.MaxValidDays = request.ValidityKind == LicenceValidityKind.None ? null : request.MaxValidDays;
                settings.ExtensionsAllowed = request.ExtensionsAllowed;
                settings.ExtensionFields = request.ExtensionsAllowed ? LicenceRules.FieldList(request.ExtensionFields) : null;
                settings.ExtensionToField = request.ExtensionsAllowed ? Blank(request.ExtensionToField) : null;
                settings.ExtensionDaysField = request.ExtensionsAllowed ? Blank(request.ExtensionDaysField) : null;
                settings.ExtensionMaxDays = request.ExtensionsAllowed ? request.ExtensionMaxDays : null;
                settings.ExtensionMaxField = request.ExtensionsAllowed ? Blank(request.ExtensionMaxField) : null;
                settings.ExtensionMaxCount = request.ExtensionsAllowed ? request.ExtensionMaxCount : null;
                settings.FixedEndMonth = request.ValidityKind == LicenceValidityKind.FixedDate ? request.FixedEndMonth : null;
                settings.FixedEndDay = request.ValidityKind == LicenceValidityKind.FixedDate ? request.FixedEndDay : null;
                settings.ShortPeriodDays = request.ValidityKind == LicenceValidityKind.FixedDate ? request.ShortPeriodDays : null;
                settings.RenewalOpensDaysBefore = request.RenewalOpensDaysBefore;
                settings.GraceDays = request.GraceDays;
                settings.RenewalOpensMonthsBefore = request.RenewalOpensMonthsBefore;
                settings.RenewalOpensOnDay = request.RenewalOpensMonthsBefore == null ? null : request.RenewalOpensOnDay;
                settings.GraceMonths = request.GraceMonths;
                settings.GraceEndsOnDay = request.GraceMonths == null ? null : request.GraceEndsOnDay;
                settings.RenewableAfterGrace = request.RenewableAfterGrace;
                settings.RenewalStart = request.RenewalStart;
                settings.RenewalMode = request.RenewalMode;
                settings.RenewalFormId = request.RenewalMode == LicenceRenewalMode.RenewalForm ? request.RenewalFormId!.Trim() : null;
                settings.RenewalFeePurpose = request.RenewalMode == LicenceRenewalMode.PaymentOnly ? request.RenewalFeePurpose!.Trim() : null;
                settings.ReminderDays = LicenceRules.ReminderDays(request.ReminderDays) is { Count: > 0 } days ? string.Join(",", days) : null;
                settings.IssueFeePurpose = request.IssueOn == LicenceIssueOn.FeePaid ? request.IssueFeePurpose!.Trim().ToLowerInvariant() : null;
                settings.RenewalNumbering = request.RenewalNumbering;
                settings.EarlierNumbering = request.EarlierNumbering;
                settings.MigratedNumbering = request.MigratedNumbering;
                settings.EarlierMustMatchRecords = request.EarlierMustMatchRecords && !string.IsNullOrWhiteSpace(request.ExistingNumberField);
                settings.ReformatPattern = UsesReformat(request) ? request.ReformatPattern!.Trim() : Blank(request.ReformatPattern);
                settings.OldSerialPattern = Blank(request.OldSerialPattern);
                var carried = (request.CarriedValues ?? new()).Where(v => !string.IsNullOrWhiteSpace(v.Key))
                    .Select(v => new CarriedValue { Key = v.Key.Trim(), From = Blank(v.From), Label = Blank(v.Label) }).ToList();
                settings.CarriedValuesJson = carried.Count == 0 ? null : JsonSerializer.Serialize(carried, DocumentIssuingService.JsonOptions);
                settings.RenewalEditableFields = LicenceRules.FieldList(request.RenewalEditableFields);
                settings.AmendmentsAllowed = request.AmendmentsAllowed;
                settings.AmendmentFields = request.AmendmentsAllowed ? LicenceRules.FieldList(request.AmendmentFields) : null;
                var types = request.AmendmentsAllowed ? (request.AmendmentTypes ?? new()).Where(t => !string.IsNullOrWhiteSpace(t.Value))
                    .Select(t => new AmendmentType { Value = t.Value.Trim(), Label = Blank(t.Label), Fields = LicenceRules.FieldList(t.Fields) ?? string.Empty }).ToList() : new();
                settings.AmendmentTypeField = types.Count > 0 ? Blank(request.AmendmentTypeField) : null;
                settings.AmendmentTypesJson = types.Count > 0 ? JsonSerializer.Serialize(types, DocumentIssuingService.JsonOptions) : null;
                settings.AmendmentWhileRenewalDue = request.AmendmentsAllowed && request.AmendmentWhileRenewalDue;
                settings.ExistingNumberField = string.IsNullOrWhiteSpace(request.ExistingNumberField) ? null : request.ExistingNumberField.Trim();
                settings.ExternalRenewalEvidenceField = Blank(request.ExternalRenewalEvidenceField);
                settings.DocumentView = string.IsNullOrWhiteSpace(request.DocumentView) ? null : request.DocumentView.Trim();
                settings.DocumentPageSize = string.IsNullOrWhiteSpace(request.DocumentPageSize) ? null
                    : LicenceRules.PageSizes.First(p => string.Equals(p, request.DocumentPageSize.Trim(), StringComparison.OrdinalIgnoreCase));
                settings.DocumentLandscape = request.DocumentLandscape;
                settings.DocumentLabel = string.IsNullOrWhiteSpace(request.DocumentLabel) ? null : request.DocumentLabel.Trim();
                settings.ApplicantCanDownload = request.ApplicantCanDownload;
                settings.IssueActionKey = request.IssueOn == LicenceIssueOn.Action ? request.IssueActionKey!.Trim() : null;
                settings.TemplateCode = string.IsNullOrWhiteSpace(request.TemplateCode) ? null : request.TemplateCode.Trim();
                settings.VariantsJson = DocumentIssuingService.WriteVariants(request.Variants);
                settings.IsActive = request.IsActive;
                await _db.SaveChangesAsync(cancellationToken);
                return ToDto(settings);
            });

        private static bool UsesReformat(LicenceSettingsDto request) =>
            request.RenewalNumbering == LicenceNumbering.Reformat || request.EarlierNumbering == LicenceNumbering.Reformat
            || request.MigratedNumbering == LicenceNumbering.Reformat;

        private static string? CarriedValuesProblem(List<CarriedValue>? values)
        {
            var list = (values ?? new()).Where(v => !string.IsNullOrWhiteSpace(v.Key) || !string.IsNullOrWhiteSpace(v.From)).ToList();
            if (list.Count > 20)
                return "At most 20 carried values.";
            if (list.Any(v => !LicenceRules.IsValidValueKey(v.Key?.Trim())))
                return "Each carried value needs a name of letters, digits and _ (starting with a letter), e.g. renewalAmount.";
            if (list.GroupBy(v => v.Key.Trim(), StringComparer.OrdinalIgnoreCase).Any(g => g.Count() > 1))
                return "Each carried value has its own name.";
            if (list.Any(v => (v.From?.Trim().Length ?? 0) > 200 || (v.Label?.Trim().Length ?? 0) > 100))
                return "A carried value's source is at most 200 characters and its label 100.";
            return null;
        }

        private static string? AmendmentTypesProblem(LicenceSettingsDto request)
        {
            var types = (request.AmendmentTypes ?? new()).Where(t => !string.IsNullOrWhiteSpace(t.Value) || !string.IsNullOrWhiteSpace(t.Fields)).ToList();
            if (!request.AmendmentsAllowed || types.Count == 0)
                return null;
            if (string.IsNullOrWhiteSpace(request.AmendmentTypeField) || request.AmendmentTypeField.Trim().Length > 100)
                return "Name the question where the holder chooses the type of change.";
            if (types.Count > 30)
                return "At most 30 types of change.";
            if (types.Any(t => string.IsNullOrWhiteSpace(t.Value) || t.Value.Trim().Length > 100 || string.IsNullOrWhiteSpace(t.Fields) || t.Fields.Length > 2000))
                return "Each type of change needs its answer (as the type question gives it) and the questions it opens.";
            if (types.GroupBy(t => t.Value.Trim(), StringComparer.OrdinalIgnoreCase).Any(g => g.Count() > 1))
                return "Each type of change is listed once.";
            return null;
        }

        private static bool ValidDayOfYear(int? month, int? day) =>
            month is >= 1 and <= 12 && day is >= 1 && day <= DateTime.DaysInMonth(2024, month.Value);

        // ------------------------------------------------------------------ issuing

        public Task<LicensingResult<LicenceDto>> IssueAsync(IssueLicenceRequest request, string? actorId, CancellationToken cancellationToken = default) =>
            RunAsync(async () =>
            {
                var subjectId = (request.SubjectId ?? string.Empty).Trim();
                if (subjectId.Length == 0 || string.IsNullOrWhiteSpace(request.HolderUserId))
                    throw new LicensingException(LicensingErrorCode.Validation, "Say which application and holder the licence is for.");

                var existing = await _db.utblLicLicences.AsNoTracking().FirstOrDefaultAsync(l => l.SubjectId == subjectId, cancellationToken);
                if (existing != null)
                    return await ToDtoAsync(existing, cancellationToken);

                // A registered renewal continues its licence, under the licence's rules (a renewal form may be its own
                // application type); a registered change request replaces it with a new version
                var previous = await _db.utblLicLicences
                    .FirstOrDefaultAsync(l => l.RenewalSubjectId == subjectId && l.Status == LicenceStatus.Active, cancellationToken);
                var amended = previous == null
                    ? await _db.utblLicLicences.FirstOrDefaultAsync(l => l.AmendmentSubjectId == subjectId && l.Status == LicenceStatus.Active, cancellationToken)
                    : null;
                var serviceCode = previous?.ServiceCode ?? amended?.ServiceCode ?? request.ServiceCode;
                var settings = await _db.utblLicSettings.AsNoTracking()
                    .FirstOrDefaultAsync(s => s.ServiceCode == serviceCode && s.IsActive, cancellationToken)
                    ?? throw new LicensingException(LicensingErrorCode.InvalidState, "This application type issues no licence (no licence rules).");

                // An earlier number the applicant entered: a licence in the records (imported, or issued here) is
                // continued like a renewal; any other number is numbered as the service says
                var earlier = Trim(request.EarlierNumber?.Trim(), 100);
                var numbering = settings.RenewalNumbering;
                if (previous == null && amended == null && earlier != null)
                {
                    var recorded = await _db.utblLicLicences
                        .Where(l => l.ServiceCode == settings.ServiceCode && (l.LicenceNumber == earlier || l.EarlierNumber == earlier))
                        .OrderByDescending(l => l.IssuedOn).ThenByDescending(l => l.Version)
                        .ToListAsync(cancellationToken);
                    if (recorded.Count > 0)
                    {
                        previous = recorded.FirstOrDefault(l => l.Status == LicenceStatus.Active)
                            ?? throw new LicensingException(LicensingErrorCode.Validation, recorded[0].Status == LicenceStatus.Revoked
                                ? $"Licence {earlier} was cancelled; it cannot be continued."
                                : $"Licence {earlier} was renewed or replaced already; enter the latest number.");
                        if ((previous.RenewalSubjectId != null && previous.RenewalSubjectId != subjectId)
                            || (previous.AmendmentSubjectId != null && previous.AmendmentSubjectId != subjectId))
                            throw new LicensingException(LicensingErrorCode.Validation, $"Licence {earlier} is being renewed or changed by another application.");
                        // Continued like a renewal: only while it can be renewed (a licence that never expires: any time)
                        if (previous.ValidTo != null && LicenceRules.Renewal(previous, settings, Today()) is { CanRenew: false } state)
                            throw new LicensingException(LicensingErrorCode.Validation, $"Licence {earlier} cannot be continued now: {state.Reason ?? "it cannot be renewed"}");
                        numbering = previous.IsImported ? settings.MigratedNumbering : settings.RenewalNumbering;
                        earlier = null;
                    }
                    else if (settings.EarlierMustMatchRecords)
                        throw new LicensingException(LicensingErrorCode.Validation, $"Licence number {earlier} is not in the records of {settings.Name}. Check the number.");
                }

                var issuedOn = request.IssuedOn ?? DateTime.Now;
                var licence = new utblLicLicence
                {
                    ServiceCode = settings.ServiceCode,
                    SubjectId = subjectId,
                    SubjectNumber = Trim(request.SubjectNumber, 100),
                    HolderUserId = request.HolderUserId.Trim(),
                    IssuedOn = issuedOn,
                    IssuedById = actorId,
                    SnapshotJson = string.IsNullOrWhiteSpace(request.SnapshotJson) ? null : request.SnapshotJson
                };
                // Another title or template by an answer (e.g. Non-Encumbrance Certificate), fixed now
                if (DocumentModel.Choose(DocumentIssuingService.Read<List<DocumentVariant>>(settings.VariantsJson), DocumentModel.Build(request.SnapshotJson, null, null)) is { } variant)
                {
                    licence.Title = string.IsNullOrWhiteSpace(variant.Name) ? null : variant.Name.Trim();
                    if (variant.TemplateCode != null || variant.DocumentView != null)
                        (licence.TemplateCode, licence.DocumentView) = (variant.TemplateCode, variant.DocumentView);
                }

                string? keptNumber = null;
                var model = DocumentModel.Build(request.SnapshotJson, null, null);
                if (previous != null)
                {
                    (licence.ValidFrom, licence.ValidTo) = LicenceRules.RenewedValidity(settings, previous, issuedOn, model);
                    licence.PreviousLicenceId = previous.Id;
                    previous.Status = LicenceStatus.Renewed;
                    previous.RenewedByLicenceId = licence.Id;
                    previous.RenewalSubjectId = null;
                    (keptNumber, licence.Version, licence.EarlierNumber) = await NumberFromAsync(settings, numbering, previous.LicenceNumber, previous.Version, issuedOn, cancellationToken);
                }
                else if (amended != null)
                {
                    // The same licence, changed: number and validity stay; extended: the expiry moves
                    (licence.ValidFrom, licence.ValidTo) = (amended.ValidFrom, amended.ValidTo);
                    licence.ExtensionCount = amended.ExtensionCount;
                    if (amended.AmendmentKind == LicenceAmendmentKind.Extension && amended.ValidTo != null)
                    {
                        licence.ValidTo = LicenceRules.ExtendedTo(settings, amended.ValidTo.Value, model);
                        licence.ExtensionCount++;
                    }
                    licence.PreviousLicenceId = amended.Id;
                    licence.Version = amended.Version + 1;
                    keptNumber = amended.LicenceNumber;
                    amended.Status = LicenceStatus.Superseded;
                    amended.AmendedByLicenceId = licence.Id;
                    amended.AmendmentSubjectId = null;
                    amended.AmendmentKind = null;
                }
                else
                {
                    (licence.ValidFrom, licence.ValidTo) = LicenceRules.Validity(settings, model, issuedOn);
                    // The first renewal of a licence outside the records: keep this licence Active and remember
                    // the issuance kind separately. Never use file evidence to bypass a recorded renewal or change.
                    licence.IsExternalRenewal = HasExternalRenewalEvidence(model, settings.ExternalRenewalEvidenceField);
                    // A number from before this system, not in the records: kept, rewritten or replaced
                    if (earlier != null && string.IsNullOrWhiteSpace(request.LicenceNumber))
                    {
                        string? number;
                        (number, licence.Version, licence.EarlierNumber) = await NumberFromAsync(settings, settings.EarlierNumbering, earlier, 0, issuedOn, cancellationToken);
                        request.LicenceNumber = number;
                    }
                }

                // Values carried from version to version: the application's answer, else the earlier version's
                licence.ValuesJson = CarryValues(settings, previous?.ValuesJson ?? amended?.ValuesJson, model);

                var continues = keptNumber != null;
                licence.LicenceNumber = keptNumber ?? (string.IsNullOrWhiteSpace(request.LicenceNumber)
                    ? await NextNumberAsync(settings, issuedOn, cancellationToken)
                    : request.LicenceNumber.Trim());
                if (licence.LicenceNumber.Length > 100)
                    throw new LicensingException(LicensingErrorCode.Validation, "The licence number is too long.");
                if (!continues && await _db.utblLicLicences.AnyAsync(l => l.LicenceNumber == licence.LicenceNumber, cancellationToken))
                    throw new LicensingException(LicensingErrorCode.Conflict, $"Licence number {licence.LicenceNumber} is already used.");
                if (continues && await _db.utblLicLicences.AnyAsync(l => l.LicenceNumber == licence.LicenceNumber && l.Version == licence.Version, cancellationToken))
                    throw new LicensingException(LicensingErrorCode.Conflict, $"Licence number {licence.LicenceNumber} version {licence.Version} is already recorded.");

                _db.utblLicLicences.Add(licence);
                try
                {
                    await _db.SaveChangesAsync(cancellationToken);
                }
                catch (DbUpdateException)
                {
                    // Issued at the same moment from elsewhere (certificate page and workflow): that one stands
                    _db.ChangeTracker.Clear();
                    var winner = await _db.utblLicLicences.AsNoTracking().FirstOrDefaultAsync(l => l.SubjectId == subjectId, cancellationToken);
                    if (winner == null)
                        throw;
                    return await ToDtoAsync(winner, cancellationToken);
                }

                _logger.LogInformation("Licence {Number} issued for {Subject} ({Service})", licence.LicenceNumber, subjectId, settings.ServiceCode);
                return ToDto(licence, settings);
            });

        // SurveyJS saves file answers as an array of file objects (content is the preview URL, filePath the
        // storage path). Ignore an empty answer or arbitrary non-file values. Approval of the application,
        // not this display classification, is responsible for verifying the actual certificate.
        private static bool HasExternalRenewalEvidence(JsonObject model, string? field)
        {
            if (string.IsNullOrWhiteSpace(field) || model["data"] is not JsonObject data)
                return false;

            return data[field] switch
            {
                JsonArray files => files.OfType<JsonObject>().Any(IsUploadedFile),
                JsonObject file => IsUploadedFile(file),
                _ => false
            };
        }

        private static bool IsUploadedFile(JsonObject file) =>
            IsStoredFileReference(file["filePath"]) || IsStoredFileReference(file["content"]);

        private static bool IsStoredFileReference(JsonNode? node)
        {
            if (node is not JsonValue value || !value.TryGetValue<string>(out var path) || string.IsNullOrWhiteSpace(path))
                return false;

            path = path.Trim();
            const string proxyPrefix = "/Files/Serve?path=";
            if (path.StartsWith(proxyPrefix, StringComparison.OrdinalIgnoreCase))
                path = Uri.UnescapeDataString(path[proxyPrefix.Length..].Split('&')[0]);

            return path.StartsWith("/uploads/", StringComparison.OrdinalIgnoreCase) && path.Length > "/uploads/".Length;
        }

        /// <summary>
        /// The number of a licence that follows an earlier number: kept (the next version), rewritten by the service's
        /// pattern (the next version when it comes out the same) or new (the earlier one remembered). Null number: the
        /// caller gives a new one. Version 0 is a number from before this system.
        /// </summary>
        private async Task<(string? Number, int Version, string? Earlier)> NumberFromAsync(utblLicSettings settings, LicenceNumbering numbering, string earlier,
            int earlierVersion, DateTime issuedOn, CancellationToken cancellationToken)
        {
            switch (numbering)
            {
                case LicenceNumbering.Keep:
                    return (earlier, earlierVersion + 1, null);
                case LicenceNumbering.Reformat:
                    var number = string.IsNullOrWhiteSpace(settings.ReformatPattern) ? null
                        : LicenceRules.Reformat(settings.ReformatPattern, earlier, settings.OldSerialPattern, settings.ServiceCode, issuedOn)
                        ?? throw new LicensingException(LicensingErrorCode.Validation, $"Licence number {earlier} has no serial to keep; check the number.");
                    if (number == null || number == earlier)
                        return (earlier, earlierVersion + 1, null);
                    if (number.Length > 100)
                        throw new LicensingException(LicensingErrorCode.Validation, "The rewritten licence number is too long.");
                    // A rewritten number is a number of its own (version 1), unless an earlier version already has it
                    var last = await _db.utblLicLicences.Where(l => l.LicenceNumber == number).MaxAsync(l => (int?)l.Version, cancellationToken);
                    return last == null ? (number, 1, earlier)
                        : throw new LicensingException(LicensingErrorCode.Conflict, $"Licence number {number} (from {earlier}) is already used.");
                default:
                    return (await NextNumberAsync(settings, issuedOn, cancellationToken), 1, earlier);
            }
        }

        /// <summary>The carried values of a new version: each one's answer in the application when given, else the earlier version's.</summary>
        internal static string? CarryValues(utblLicSettings settings, string? earlierJson, JsonObject model)
        {
            var values = ParseObject(earlierJson);
            foreach (var carried in DocumentIssuingService.Read<List<CarriedValue>>(settings.CarriedValuesJson) ?? new())
            {
                if (!LicenceRules.IsValidValueKey(carried.Key))
                    continue;
                var answer = DocumentModel.Resolve(model, string.IsNullOrWhiteSpace(carried.From) ? "data." + carried.Key : carried.From);
                var node = answer switch
                {
                    null => null,
                    JsonNode json => json.DeepClone(),
                    _ => JsonSerializer.SerializeToNode(answer)
                };
                if (node == null || (node is JsonValue text && text.TryGetValue<string>(out var s) && string.IsNullOrWhiteSpace(s)))
                    continue;
                values[carried.Key] = node;
            }
            return values.Count == 0 ? null : values.ToJsonString();
        }

        private static JsonObject ParseObject(string? json)
        {
            if (string.IsNullOrWhiteSpace(json))
                return new JsonObject();
            try
            {
                return JsonNode.Parse(json) as JsonObject ?? new JsonObject();
            }
            catch (JsonException)
            {
                return new JsonObject();
            }
        }

        public async Task<IReadOnlyList<LicenceHistoryEntryDto>> GetHistoryAsync(Guid licenceId, CancellationToken cancellationToken = default)
        {
            var chain = new List<utblLicLicence>();
            var current = await _db.utblLicLicences.AsNoTracking().FirstOrDefaultAsync(l => l.Id == licenceId, cancellationToken);
            if (current == null)
                return Array.Empty<LicenceHistoryEntryDto>();
            // Back to the first version, then on to the latest
            for (var back = current; back != null && chain.Count < MaxHistory; )
            {
                chain.Insert(0, back);
                var previousId = back.PreviousLicenceId;
                back = previousId == null ? null : await _db.utblLicLicences.AsNoTracking().FirstOrDefaultAsync(l => l.Id == previousId, cancellationToken);
            }
            for (var next = current; chain.Count < MaxHistory; )
            {
                var nextId = next.RenewedByLicenceId ?? next.AmendedByLicenceId;
                next = nextId == null ? null! : (await _db.utblLicLicences.AsNoTracking().FirstOrDefaultAsync(l => l.Id == nextId, cancellationToken))!;
                if (next == null || chain.Any(l => l.Id == next.Id))
                    break;
                chain.Add(next);
            }

            return chain.Select((l, i) => new LicenceHistoryEntryDto
            {
                Id = l.Id,
                LicenceNumber = l.LicenceNumber,
                EarlierNumber = l.EarlierNumber,
                Version = l.Version,
                SubjectNumber = l.SubjectNumber,
                IssuedOn = l.IssuedOn,
                ValidFrom = l.ValidFrom,
                ValidTo = l.ValidTo,
                Status = l.Status,
                IsImported = l.IsImported,
                Kind = l.IsImported ? "Imported" : i == 0 ? (l.IsExternalRenewal ? "Renewed (external)" : l.EarlierNumber != null ? "Issued (earlier number entered)" : "Issued")
                    : chain[i - 1].AmendedByLicenceId == l.Id ? (l.ExtensionCount > chain[i - 1].ExtensionCount ? "Extended" : "Changed")
                    : "Renewed",
                Values = l.ValuesJson == null ? null : ParseObject(l.ValuesJson)
            }).ToList();
        }

        public async Task<LicenceDto?> FindEarlierAsync(string serviceCode, string number, CancellationToken cancellationToken = default)
        {
            var earlier = (number ?? string.Empty).Trim();
            if (earlier.Length is 0 or > 100)
                return null;
            var licence = await _db.utblLicLicences.AsNoTracking()
                .Where(l => l.ServiceCode == serviceCode && l.Status == LicenceStatus.Active && (l.LicenceNumber == earlier || l.EarlierNumber == earlier))
                .OrderByDescending(l => l.IssuedOn).ThenByDescending(l => l.Version)
                .FirstOrDefaultAsync(cancellationToken);
            return licence == null ? null : await ToDtoAsync(licence, cancellationToken);
        }

        private const int MaxHistory = 200;

        private Task<string> NextNumberAsync(utblLicSettings settings, DateTime issuedOn, CancellationToken cancellationToken) =>
            NextNumberAsync(_db, settings.ServiceCode, settings.ServiceCode, settings.NumberPattern, issuedOn,
                number => _db.utblLicLicences.AnyAsync(l => l.LicenceNumber == number, cancellationToken), cancellationToken);

        /// <summary>
        /// The next running number of the pattern's period, counted under <paramref name="sequenceKey"/> (a service, or
        /// "service#document"); a number taken meanwhile (<paramref name="taken"/>) is skipped.
        /// </summary>
        internal static async Task<string> NextNumberAsync(LicensingDbContext db, string sequenceKey, string serviceCode, string pattern, DateTime issuedOn,
            Func<string, Task<bool>> taken, CancellationToken cancellationToken)
        {
            var period = LicenceRules.Period(pattern, issuedOn);
            for (var attempt = 0; attempt < 5; attempt++)
            {
                var sequence = await db.utblLicSequences.FirstOrDefaultAsync(s => s.ServiceCode == sequenceKey && s.Period == period, cancellationToken);
                if (sequence == null)
                {
                    sequence = new utblLicSequence { ServiceCode = sequenceKey, Period = period };
                    db.utblLicSequences.Add(sequence);
                }
                sequence.LastValue++;
                try
                {
                    await db.SaveChangesAsync(cancellationToken);
                    var number = LicenceRules.Number(pattern, serviceCode, issuedOn, sequence.LastValue);
                    if (!await taken(number))
                        return number;
                    // Used already (e.g. given by the host): take the next one
                }
                catch (DbUpdateException)
                {
                    db.Entry(sequence).State = EntityState.Detached;
                }
            }
            throw new LicensingException(LicensingErrorCode.Conflict, "No number could be given. Please try again.");
        }

        // ------------------------------------------------------------------ reading

        public async Task<LicenceDto?> GetAsync(Guid licenceId, CancellationToken cancellationToken = default)
        {
            var licence = await _db.utblLicLicences.AsNoTracking().FirstOrDefaultAsync(l => l.Id == licenceId, cancellationToken);
            return licence == null ? null : await ToDtoAsync(licence, cancellationToken);
        }

        public async Task<LicenceDto?> GetForSubjectAsync(string subjectId, CancellationToken cancellationToken = default)
        {
            var licence = await _db.utblLicLicences.AsNoTracking().FirstOrDefaultAsync(l => l.SubjectId == subjectId, cancellationToken);
            return licence == null ? null : await ToDtoAsync(licence, cancellationToken);
        }

        public async Task<int> RefreshSnapshotAsync(string subjectId, string snapshotJson, CancellationToken cancellationToken = default)
        {
            if (string.IsNullOrWhiteSpace(subjectId) || string.IsNullOrWhiteSpace(snapshotJson))
                return 0;
            var licences = await _db.utblLicLicences
                .Where(l => l.SubjectId == subjectId && l.Status == LicenceStatus.Active)
                .ToListAsync(cancellationToken);
            var documents = await _db.utblLicDocuments
                .Where(d => d.SubjectId == subjectId && d.Status == LicenceStatus.Active)
                .ToListAsync(cancellationToken);
            foreach (var licence in licences)
                licence.SnapshotJson = snapshotJson;
            foreach (var document in documents)
                document.SnapshotJson = snapshotJson;
            await _db.SaveChangesAsync(cancellationToken);
            return licences.Count + documents.Count;
        }

        public async Task<LicenceDto?> GetRenewedByAsync(string renewalSubjectId, CancellationToken cancellationToken = default)
        {
            var licence = await _db.utblLicLicences.AsNoTracking()
                .FirstOrDefaultAsync(l => l.RenewalSubjectId == renewalSubjectId
                    || (l.RenewedByLicenceId != null && _db.utblLicLicences.Any(n => n.Id == l.RenewedByLicenceId && n.SubjectId == renewalSubjectId)), cancellationToken);
            return licence == null ? null : await ToDtoAsync(licence, cancellationToken);
        }

        public async Task<LicencePage> ListAsync(LicenceQuery query, CancellationToken cancellationToken = default)
        {
            var pageSize = Math.Clamp(query.PageSize, 1, MaxPageSize);
            var page = Math.Max(1, query.Page);
            var licences = _db.utblLicLicences.AsNoTracking();
            if (!string.IsNullOrWhiteSpace(query.ServiceCode))
                licences = licences.Where(l => l.ServiceCode == query.ServiceCode);
            if (!string.IsNullOrWhiteSpace(query.HolderUserId))
                licences = licences.Where(l => l.HolderUserId == query.HolderUserId);
            if (query.SubjectIds is { Count: > 0 })
            {
                var ids = query.SubjectIds.Where(id => !string.IsNullOrWhiteSpace(id)).Distinct().ToList();
                licences = licences.Where(l => ids.Contains(l.SubjectId) || (l.RenewalSubjectId != null && ids.Contains(l.RenewalSubjectId))
                    || (l.AmendmentSubjectId != null && ids.Contains(l.AmendmentSubjectId)));
            }
            if (!string.IsNullOrWhiteSpace(query.Search))
            {
                var term = query.Search.Trim();
                licences = licences.Where(l => l.LicenceNumber.Contains(term) || (l.SubjectNumber != null && l.SubjectNumber.Contains(term))
                    || (l.EarlierNumber != null && l.EarlierNumber.Contains(term)) || (l.HolderName != null && l.HolderName.Contains(term)));
            }
            licences = licences.OrderByDescending(l => l.IssuedOn);

            var settings = await SettingsByServiceAsync(cancellationToken);
            var today = Today();
            if (query.RenewalState != null)
            {
                // The state depends on today's date and each service's rules: worked out per licence
                var all = (await licences.ToListAsync(cancellationToken))
                    .Select(l => ToDto(l, settings.GetValueOrDefault(l.ServiceCode), today))
                    .Where(l => l.Renewal.State == query.RenewalState)
                    .ToList();
                return new LicencePage { Items = all.Skip((page - 1) * pageSize).Take(pageSize).ToList(), Total = all.Count, Page = page, PageSize = pageSize };
            }

            var total = await licences.CountAsync(cancellationToken);
            var items = await licences.Skip((page - 1) * pageSize).Take(pageSize).ToListAsync(cancellationToken);
            return new LicencePage
            {
                Items = items.Select(l => ToDto(l, settings.GetValueOrDefault(l.ServiceCode), today)).ToList(),
                Total = total, Page = page, PageSize = pageSize
            };
        }

        // ------------------------------------------------------------------ renewal

        public Task<LicensingResult<RenewalStatusDto>> GetRenewalAsync(Guid licenceId, DateTime? onDate = null, CancellationToken cancellationToken = default) =>
            RunAsync(async () =>
            {
                var licence = await _db.utblLicLicences.AsNoTracking().FirstOrDefaultAsync(l => l.Id == licenceId, cancellationToken)
                    ?? throw new LicensingException(LicensingErrorCode.NotFound, "Licence not found.");
                var settings = await _db.utblLicSettings.AsNoTracking().FirstOrDefaultAsync(s => s.ServiceCode == licence.ServiceCode, cancellationToken);
                return LicenceRules.Renewal(licence, settings, onDate ?? Today());
            });

        public Task<LicensingResult<RenewalStatusDto>> StartRenewalAsync(Guid licenceId, string renewalSubjectId, string userId, CancellationToken cancellationToken = default) =>
            RunAsync(async () =>
            {
                if (string.IsNullOrWhiteSpace(renewalSubjectId))
                    throw new LicensingException(LicensingErrorCode.Validation, "Say which application renews the licence.");
                var licence = await _db.utblLicLicences.FirstOrDefaultAsync(l => l.Id == licenceId, cancellationToken)
                    ?? throw new LicensingException(LicensingErrorCode.NotFound, "Licence not found.");
                if (licence.HolderUserId != userId)
                    throw new LicensingException(LicensingErrorCode.InvalidState, "Only the holder can renew this licence.");
                if (licence.RenewalSubjectId == renewalSubjectId)
                    return LicenceRules.Renewal(licence, await SettingsAsync(licence.ServiceCode, cancellationToken), Today());
                if (await _db.utblLicLicences.AnyAsync(l => l.SubjectId == renewalSubjectId || l.RenewalSubjectId == renewalSubjectId, cancellationToken))
                    throw new LicensingException(LicensingErrorCode.Conflict, "That application already belongs to a licence.");

                var status = LicenceRules.Renewal(licence, await SettingsAsync(licence.ServiceCode, cancellationToken), Today());
                if (!status.CanRenew)
                    throw new LicensingException(LicensingErrorCode.InvalidState, status.Reason ?? "This licence cannot be renewed now.");

                licence.RenewalSubjectId = renewalSubjectId.Trim();
                licence.RenewalStartedOn = DateTime.UtcNow;
                await _db.SaveChangesAsync(cancellationToken);
                status.RenewalSubjectId = licence.RenewalSubjectId;
                return status;
            });

        public async Task<LicensingResult> CancelRenewalAsync(string renewalSubjectId, CancellationToken cancellationToken = default)
        {
            var licence = await _db.utblLicLicences.FirstOrDefaultAsync(l => l.RenewalSubjectId == renewalSubjectId || l.AmendmentSubjectId == renewalSubjectId, cancellationToken);
            if (licence == null)
                return LicensingResult.Ok("No renewal or change in progress.");
            if (licence.RenewalSubjectId == renewalSubjectId)
            {
                licence.RenewalSubjectId = null;
                licence.RenewalStartedOn = null;
            }
            else
            {
                licence.AmendmentSubjectId = null;
                licence.AmendmentStartedOn = null;
                licence.AmendmentKind = null;
            }
            await _db.SaveChangesAsync(cancellationToken);
            return LicensingResult.Ok();
        }

        public Task<LicensingResult<LicenceDto>> StartAmendmentAsync(Guid licenceId, string amendmentSubjectId, string userId, CancellationToken cancellationToken = default) =>
            StartAmendmentAsync(licenceId, amendmentSubjectId, userId, LicenceAmendmentKind.Change, cancellationToken);

        public Task<LicensingResult<LicenceDto>> StartAmendmentAsync(Guid licenceId, string amendmentSubjectId, string userId, LicenceAmendmentKind kind,
            CancellationToken cancellationToken = default) =>
            RunAsync(async () =>
            {
                if (string.IsNullOrWhiteSpace(amendmentSubjectId))
                    throw new LicensingException(LicensingErrorCode.Validation, "Say which application changes the licence.");
                var licence = await _db.utblLicLicences.FirstOrDefaultAsync(l => l.Id == licenceId, cancellationToken)
                    ?? throw new LicensingException(LicensingErrorCode.NotFound, "Licence not found.");
                if (licence.HolderUserId != userId)
                    throw new LicensingException(LicensingErrorCode.InvalidState, "Only the holder can ask to change this licence.");
                if (licence.AmendmentSubjectId == amendmentSubjectId)
                    return await ToDtoAsync(licence, cancellationToken);

                var settings = await SettingsAsync(licence.ServiceCode, cancellationToken);
                var problem = kind == LicenceAmendmentKind.Extension ? ExtensionProblem(licence, settings)
                    : settings is not { IsActive: true, AmendmentsAllowed: true } ? "This licence cannot be changed online. Please contact the office."
                    : licence.Status != LicenceStatus.Active ? "Only a valid licence can be changed."
                    : licence.ValidTo != null && licence.ValidTo.Value.Date < Today() ? "The licence has expired: renew it (the details can be changed with the renewal)."
                    : licence.AmendmentSubjectId != null ? "A change of this licence is already in progress: see its application in the list."
                    : licence.RenewalSubjectId != null ? "The licence is being renewed: the details can be changed with the renewal."
                    : !settings.AmendmentWhileRenewalDue && LicenceRules.Renewal(licence, settings, Today()).CanRenew
                        ? "The licence is due for renewal: renew it, and change the details with the renewal."
                    : null;
                if (problem != null)
                    throw new LicensingException(LicensingErrorCode.InvalidState, problem);
                if (await _db.utblLicLicences.AnyAsync(l => l.SubjectId == amendmentSubjectId || l.RenewalSubjectId == amendmentSubjectId || l.AmendmentSubjectId == amendmentSubjectId, cancellationToken))
                    throw new LicensingException(LicensingErrorCode.Conflict, "That application already belongs to a licence.");

                licence.AmendmentSubjectId = amendmentSubjectId.Trim();
                licence.AmendmentStartedOn = DateTime.UtcNow;
                licence.AmendmentKind = kind;
                await _db.SaveChangesAsync(cancellationToken);
                return await ToDtoAsync(licence, cancellationToken);
            });

        /// <summary>Why the licence cannot be extended now (null: it can).</summary>
        internal static string? ExtensionProblem(utblLicLicence licence, utblLicSettings? settings) =>
            settings is not { IsActive: true, ExtensionsAllowed: true } ? "This licence cannot be extended online. Please contact the office."
            : licence.Status != LicenceStatus.Active ? "Only a valid licence can be extended."
            : licence.ValidTo == null ? "This licence does not expire."
            : licence.ValidTo.Value.Date < Today() ? "The licence has expired: it can no longer be extended."
            : licence.AmendmentSubjectId != null ? "A request on this licence is already in progress: see its application in the list."
            : licence.RenewalSubjectId != null ? "The licence is being renewed."
            : settings.ExtensionMaxCount is { } most && licence.ExtensionCount >= most
                ? $"This licence has been extended {licence.ExtensionCount} time(s), the most allowed."
            : null;

        public async Task<LicenceDto?> GetAmendedByAsync(string amendmentSubjectId, CancellationToken cancellationToken = default)
        {
            var licence = await _db.utblLicLicences.AsNoTracking()
                .FirstOrDefaultAsync(l => l.AmendmentSubjectId == amendmentSubjectId
                    || (l.AmendedByLicenceId != null && _db.utblLicLicences.Any(n => n.Id == l.AmendedByLicenceId && n.SubjectId == amendmentSubjectId)), cancellationToken);
            return licence == null ? null : await ToDtoAsync(licence, cancellationToken);
        }

        public Task<LicensingResult<LicenceDto>> RevokeAsync(Guid licenceId, string reason, string userId, CancellationToken cancellationToken = default) =>
            RunAsync(async () =>
            {
                if (string.IsNullOrWhiteSpace(reason))
                    throw new LicensingException(LicensingErrorCode.Validation, "Give the reason for revoking the licence.");
                var licence = await _db.utblLicLicences.FirstOrDefaultAsync(l => l.Id == licenceId, cancellationToken)
                    ?? throw new LicensingException(LicensingErrorCode.NotFound, "Licence not found.");
                if (licence.Status != LicenceStatus.Active)
                    throw new LicensingException(LicensingErrorCode.InvalidState, "Only an active licence can be revoked.");
                licence.Status = LicenceStatus.Revoked;
                licence.RevokedReason = Trim(reason.Trim(), 500);
                await _db.SaveChangesAsync(cancellationToken);
                _logger.LogInformation("Licence {Number} revoked by {User}", licence.LicenceNumber, userId);
                return await ToDtoAsync(licence, cancellationToken);
            });

        // ------------------------------------------------------------------ reminders

        public async Task<IReadOnlyList<LicenceReminder>> GetDueRemindersAsync(DateTime today, CancellationToken cancellationToken = default)
        {
            today = today.Date;
            var settings = (await SettingsByServiceAsync(cancellationToken)).Values
                .Where(s => s.IsActive && s.ValidityKind != LicenceValidityKind.None)
                .Select(s => (Settings: s, Days: LicenceRules.ReminderDays(s.ReminderDays)))
                .Where(s => s.Days.Count > 0)
                .ToDictionary(s => s.Settings.ServiceCode, StringComparer.OrdinalIgnoreCase);
            if (settings.Count == 0)
                return Array.Empty<LicenceReminder>();

            var services = settings.Keys.ToList();
            var horizon = today.AddDays(settings.Values.Max(s => s.Days[0]));
            // No reminder while a renewal is already in progress
            var candidates = await _db.utblLicLicences.AsNoTracking()
                .Where(l => l.Status == LicenceStatus.Active && l.ValidTo != null && l.ValidTo >= today && l.ValidTo <= horizon
                    && l.RenewalSubjectId == null && l.HolderUserId != "" && services.Contains(l.ServiceCode))
                .ToListAsync(cancellationToken);

            var due = new List<LicenceReminder>();
            foreach (var licence in candidates)
            {
                if (!settings.TryGetValue(licence.ServiceCode, out var rule))
                    continue;
                var daysLeft = (int)(licence.ValidTo!.Value.Date - today).TotalDays;
                // The closest reminder day not passed yet (e.g. 5 days left with 30,7,1: the 7-day reminder)
                var day = rule.Days.Where(d => d >= daysLeft).DefaultIfEmpty(-1).Min();
                if (day < 0 || (licence.LastReminderDays != null && licence.LastReminderDays <= day))
                    continue;
                due.Add(new LicenceReminder { Licence = ToDto(licence, rule.Settings, today), DaysBefore = day });
            }
            return due;
        }

        public async Task MarkRemindedAsync(Guid licenceId, int daysBefore, CancellationToken cancellationToken = default)
        {
            var licence = await _db.utblLicLicences.FirstOrDefaultAsync(l => l.Id == licenceId, cancellationToken);
            if (licence == null)
                return;
            licence.LastReminderDays = licence.LastReminderDays == null ? daysBefore : Math.Min(licence.LastReminderDays.Value, daysBefore);
            await _db.SaveChangesAsync(cancellationToken);
        }

        // ------------------------------------------------------------------ helpers

        private Task<utblLicSettings?> SettingsAsync(string serviceCode, CancellationToken cancellationToken) =>
            _db.utblLicSettings.AsNoTracking().FirstOrDefaultAsync(s => s.ServiceCode == serviceCode, cancellationToken);

        private async Task<Dictionary<string, utblLicSettings>> SettingsByServiceAsync(CancellationToken cancellationToken) =>
            (await _db.utblLicSettings.AsNoTracking().ToListAsync(cancellationToken)).ToDictionary(s => s.ServiceCode, StringComparer.OrdinalIgnoreCase);

        public async Task<LicenceDto?> GetByNumberAsync(string licenceNumber, CancellationToken cancellationToken = default)
        {
            var number = (licenceNumber ?? string.Empty).Trim();
            if (number.Length is 0 or > 100)
                return null;
            var licence = await _db.utblLicLicences.AsNoTracking()
                .Where(l => l.LicenceNumber == number)
                .OrderByDescending(l => l.Version).ThenByDescending(l => l.IssuedOn)
                .FirstOrDefaultAsync(cancellationToken)
                // A number from before (the old system's, or before it was rewritten): the licence that took it over
                ?? await _db.utblLicLicences.AsNoTracking()
                    .Where(l => l.EarlierNumber == number)
                    .OrderByDescending(l => l.IssuedOn).ThenByDescending(l => l.Version)
                    .FirstOrDefaultAsync(cancellationToken);
            return licence == null ? null : await ToDtoAsync(licence, cancellationToken);
        }

        public async Task<string?> GetSnapshotAsync(Guid licenceId, CancellationToken cancellationToken = default) =>
            await _db.utblLicLicences.AsNoTracking().Where(l => l.Id == licenceId).Select(l => l.SnapshotJson).FirstOrDefaultAsync(cancellationToken);

        private async Task<LicenceDto> ToDtoAsync(utblLicLicence licence, CancellationToken cancellationToken) =>
            ToDto(licence, await SettingsAsync(licence.ServiceCode, cancellationToken));

        private static LicenceDto ToDto(utblLicLicence l, utblLicSettings? settings, DateTime? today = null) => new()
        {
            Id = l.Id,
            ServiceCode = l.ServiceCode,
            Name = l.Title ?? settings?.Name ?? l.ServiceCode,
            TemplateCode = l.TemplateCode ?? (l.DocumentView == null ? settings?.TemplateCode : null),
            DocumentView = l.DocumentView ?? (l.TemplateCode == null ? settings?.DocumentView : null),
            SubjectId = l.SubjectId,
            SubjectNumber = l.SubjectNumber,
            LicenceNumber = l.LicenceNumber,
            HolderUserId = l.HolderUserId,
            IssuedOn = l.IssuedOn,
            ValidFrom = l.ValidFrom,
            ValidTo = l.ValidTo,
            Status = l.Status,
            RevokedReason = l.RevokedReason,
            PreviousLicenceId = l.PreviousLicenceId,
            RenewedByLicenceId = l.RenewedByLicenceId,
            RenewalSubjectId = l.RenewalSubjectId,
            Version = l.Version,
            AmendmentSubjectId = l.AmendmentSubjectId,
            AmendedByLicenceId = l.AmendedByLicenceId,
            AmendmentKind = l.AmendmentKind,
            ExtensionCount = l.ExtensionCount,
            EarlierNumber = l.EarlierNumber,
            IsImported = l.IsImported,
            IsExternalRenewal = l.IsExternalRenewal,
            HolderName = l.HolderName,
            Values = l.ValuesJson == null ? null : ParseObject(l.ValuesJson),
            Renewal = LicenceRules.Renewal(l, settings, today ?? Today())
        };

        private static LicenceSettingsDto ToDto(utblLicSettings s) => new()
        {
            Id = s.Id,
            ServiceCode = s.ServiceCode,
            Name = s.Name,
            IssueOn = s.IssueOn,
            NumberPattern = s.NumberPattern,
            ValidityKind = s.ValidityKind,
            DurationValue = s.DurationValue,
            DurationUnit = s.DurationUnit,
            FixedEndMonth = s.FixedEndMonth,
            FixedEndDay = s.FixedEndDay,
            ShortPeriodDays = s.ShortPeriodDays,
            ValidFromField = s.ValidFromField,
            ValidToField = s.ValidToField,
            DurationField = s.DurationField,
            ValidityRules = DocumentIssuingService.Read<List<ValidityRule>>(s.ValidityRulesJson) ?? new(),
            MaxValidDays = s.MaxValidDays,
            ExtensionsAllowed = s.ExtensionsAllowed,
            ExtensionFields = s.ExtensionFields,
            ExtensionToField = s.ExtensionToField,
            ExtensionDaysField = s.ExtensionDaysField,
            ExtensionMaxDays = s.ExtensionMaxDays,
            ExtensionMaxField = s.ExtensionMaxField,
            ExtensionMaxCount = s.ExtensionMaxCount,
            RenewalOpensDaysBefore = s.RenewalOpensDaysBefore,
            GraceDays = s.GraceDays,
            RenewalOpensMonthsBefore = s.RenewalOpensMonthsBefore,
            RenewalOpensOnDay = s.RenewalOpensOnDay,
            GraceMonths = s.GraceMonths,
            GraceEndsOnDay = s.GraceEndsOnDay,
            RenewableAfterGrace = s.RenewableAfterGrace,
            RenewalStart = s.RenewalStart,
            RenewalMode = s.RenewalMode,
            RenewalFormId = s.RenewalFormId,
            RenewalFeePurpose = s.RenewalFeePurpose,
            ReminderDays = s.ReminderDays,
            IssueFeePurpose = s.IssueFeePurpose,
            RenewalNumbering = s.RenewalNumbering,
            EarlierNumbering = s.EarlierNumbering,
            MigratedNumbering = s.MigratedNumbering,
            EarlierMustMatchRecords = s.EarlierMustMatchRecords,
            ReformatPattern = s.ReformatPattern,
            OldSerialPattern = s.OldSerialPattern,
            CarriedValues = DocumentIssuingService.Read<List<CarriedValue>>(s.CarriedValuesJson) ?? new(),
            RenewalEditableFields = s.RenewalEditableFields,
            AmendmentsAllowed = s.AmendmentsAllowed,
            AmendmentFields = s.AmendmentFields,
            AmendmentTypeField = s.AmendmentTypeField,
            AmendmentTypes = DocumentIssuingService.Read<List<AmendmentType>>(s.AmendmentTypesJson) ?? new(),
            AmendmentWhileRenewalDue = s.AmendmentWhileRenewalDue,
            ExistingNumberField = s.ExistingNumberField,
            ExternalRenewalEvidenceField = s.ExternalRenewalEvidenceField,
            DocumentView = s.DocumentView,
            DocumentPageSize = s.DocumentPageSize,
            DocumentLandscape = s.DocumentLandscape,
            DocumentLabel = s.DocumentLabel,
            ApplicantCanDownload = s.ApplicantCanDownload,
            IssueActionKey = s.IssueActionKey,
            TemplateCode = s.TemplateCode,
            Variants = DocumentIssuingService.Read<List<DocumentVariant>>(s.VariantsJson) ?? new(),
            IsActive = s.IsActive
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
