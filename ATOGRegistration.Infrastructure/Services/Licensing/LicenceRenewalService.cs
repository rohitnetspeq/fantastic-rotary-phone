using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using ATOGRegistration.Application.DTOs;
using ATOGRegistration.Application.Interfaces;
using ATOGRegistration.Domain.Enums;
using ATOGRegistration.Infrastructure.Data;
using ATOGRegistration.Licensing.Interfaces;
using ATOGRegistration.Licensing.Models.Dtos;
using ATOGRegistration.Licensing.Models.Enums;
using ATOGRegistration.Shared.Models;
using ATOGRegistration.Workflow.Interfaces;
using System.Text.Json;

namespace ATOGRegistration.Infrastructure.Services.Licensing
{
    /// <summary>
    /// The Renew button: registers the renewal with ATOGRegistration.Licensing (one at a time, only while renewal is open, in
    /// the grace period or allowed late) and creates the renewal application as a draft prefilled from the licence's
    /// last application. How the holder goes on depends on the service's renewal mode (Admin → Licences → Rules):
    /// the same form or a separate renewal form, continued like any draft (its workflow tells new and renewal
    /// applications apart with a Condition on data.isRenewal, set by <see cref="RenewalFormData"/>); or only the
    /// renewal fee, after which <see cref="LicenceRenewalPaymentHandler"/> renews the licence.
    /// </summary>
    public class LicenceRenewalService : ILicenceRenewalService
    {
        private readonly ILicensingService _licensing;
        private readonly IFormSubmissionService _forms;
        private readonly ApplicationDbContext _context;
        private readonly ILogger<LicenceRenewalService> _logger;

        public LicenceRenewalService(ILicensingService licensing, IFormSubmissionService forms, ApplicationDbContext context, ILogger<LicenceRenewalService> logger)
        {
            _licensing = licensing;
            _forms = forms;
            _context = context;
            _logger = logger;
        }

        public async Task<Result<RenewalApplicationDto>> StartAsync(Guid licenceId, string userId)
        {
            var licence = await _licensing.GetAsync(licenceId);
            if (licence == null || licence.HolderUserId != userId)
                return Result<RenewalApplicationDto>.Fail("Licence not found.");

            var settings = await _licensing.GetSettingsAsync(licence.ServiceCode);
            var feePurpose = settings?.RenewalMode == LicenceRenewalMode.PaymentOnly ? settings.RenewalFeePurpose : null;

            // Started before: continue the draft (a submitted one is followed in the applications list)
            if (licence.RenewalSubjectId is { } started)
            {
                var draft = await LatestSubmissionAsync(started);
                var status = await _context.utblFormBuilderApplications.AsNoTracking()
                    .Where(a => a.Id == started).Select(a => (ApplicationStatus?)a.Status).FirstOrDefaultAsync();
                if (draft == null || status is not (ApplicationStatus.Draft or ApplicationStatus.PaymentPending))
                    return Result<RenewalApplicationDto>.Fail("The renewal of this licence is already in progress: see its application in the list.");

                // Paying later: saved again so the days late (late fee) are today's
                if (feePurpose != null)
                {
                    var refreshed = await _forms.UpdateSubmissionAsync(draft.Id, new UpdateFormDto
                    {
                        SubmissionId = draft.Id,
                        FormDefinitionId = draft.FormDefinitionId,
                        ApplicationId = started,
                        FormData = Parse(draft.DataJson),
                        SaveOnly = true
                    }, userId);
                    if (!refreshed.IsSuccess)
                        _logger.LogWarning("Renewal {Application}: days late not refreshed ({Message})", started, refreshed.Message);
                }
                return Result<RenewalApplicationDto>.Succeed(ToDto(licence, started, draft.FormDefinitionId, feePurpose, continued: true), "The renewal you started is opened.");
            }

            if (!licence.Renewal.CanRenew)
                return Result<RenewalApplicationDto>.Fail(licence.Renewal.Reason ?? "This licence cannot be renewed now.");

            var last = await LatestSubmissionAsync(licence.SubjectId);
            if (last == null)
                return Result<RenewalApplicationDto>.Fail("The application this licence was issued for was not found, so the renewal cannot be prefilled.");

            // The same form (also for a payment-only renewal, which keeps the details on record), or the renewal form
            var formId = last.FormDefinitionId;
            if (settings?.RenewalMode == LicenceRenewalMode.RenewalForm)
            {
                formId = settings.RenewalFormId ?? string.Empty;
                if (!await _context.utblFormBuilderFormDefinitions.AsNoTracking().AnyAsync(f => f.Id == formId))
                    return Result<RenewalApplicationDto>.Fail("The renewal form of this licence is not available. Please contact the office.");
            }

            // Registered first, so two clicks cannot start two renewals; released again if the draft is not saved
            var applicationId = Guid.NewGuid().ToString();
            var registered = await _licensing.StartRenewalAsync(licenceId, applicationId, userId);
            if (!registered.Success)
                return Result<RenewalApplicationDto>.Fail(registered.Message ?? "This licence cannot be renewed now.");

            var formData = Parse(last.DataJson);
            foreach (var key in RenewalFormKeys.All)
                formData.Remove(key);

            // Answers carry over to the renewal form where its questions have the same names
            var saved = await _forms.SubmitFormAsync(new SubmitFormDto
            {
                FormDefinitionId = formId,
                ApplicationId = applicationId,
                FormData = formData,
                SaveAsDraft = true
            }, userId);
            if (!saved.IsSuccess)
            {
                await _licensing.CancelRenewalAsync(applicationId);
                return Result<RenewalApplicationDto>.Fail(saved.Message ?? "The renewal application could not be created.");
            }

            _logger.LogInformation("Renewal {Application} of licence {Number} started by {User}", applicationId, licence.LicenceNumber, userId);
            return Result<RenewalApplicationDto>.Succeed(ToDto(licence, applicationId, formId, feePurpose, continued: false),
                feePurpose != null ? "Pay the renewal fee to renew the licence." : "The renewal application is ready: check the details and submit it.");
        }

        public Task<Result<RenewalApplicationDto>> StartAmendmentAsync(Guid licenceId, string userId) =>
            StartRequestAsync(licenceId, userId, LicenceAmendmentKind.Change);

        public Task<Result<RenewalApplicationDto>> StartExtensionAsync(Guid licenceId, string userId) =>
            StartRequestAsync(licenceId, userId, LicenceAmendmentKind.Extension);

        /// <summary>A change or extension request: a draft of the licence's form, prefilled from its application.</summary>
        private async Task<Result<RenewalApplicationDto>> StartRequestAsync(Guid licenceId, string userId, LicenceAmendmentKind kind)
        {
            var licence = await _licensing.GetAsync(licenceId);
            if (licence == null || licence.HolderUserId != userId)
                return Result<RenewalApplicationDto>.Fail("Licence not found.");
            var what = kind == LicenceAmendmentKind.Extension ? "extension" : "change";

            // Started before: continue the draft (a submitted one is followed in the applications list)
            if (licence.AmendmentSubjectId is { } started)
            {
                var draft = await LatestSubmissionAsync(started);
                var status = await _context.utblFormBuilderApplications.AsNoTracking()
                    .Where(a => a.Id == started).Select(a => (ApplicationStatus?)a.Status).FirstOrDefaultAsync();
                return draft == null || status is not (ApplicationStatus.Draft or ApplicationStatus.PaymentPending) || licence.AmendmentKind != kind
                    ? Result<RenewalApplicationDto>.Fail("A request on this licence is already in progress: see its application in the list.")
                    : Result<RenewalApplicationDto>.Succeed(ToDto(licence, started, draft.FormDefinitionId, null, continued: true), $"The {what} you started is opened.");
            }

            var last = await LatestSubmissionAsync(licence.SubjectId);
            if (last == null)
                return Result<RenewalApplicationDto>.Fail($"The application this licence was issued for was not found, so the {what} cannot be prefilled.");

            var applicationId = Guid.NewGuid().ToString();
            var registered = await _licensing.StartAmendmentAsync(licenceId, applicationId, userId, kind);
            if (!registered.Success)
                return Result<RenewalApplicationDto>.Fail(registered.Message ?? $"This licence cannot be {(kind == LicenceAmendmentKind.Extension ? "extended" : "changed")} now.");

            var formData = Parse(last.DataJson);
            foreach (var key in RenewalFormKeys.All)
                formData.Remove(key);
            var saved = await _forms.SubmitFormAsync(new SubmitFormDto
            {
                FormDefinitionId = last.FormDefinitionId,
                ApplicationId = applicationId,
                FormData = formData,
                SaveAsDraft = true
            }, userId);
            if (!saved.IsSuccess)
            {
                await _licensing.CancelRenewalAsync(applicationId);
                return Result<RenewalApplicationDto>.Fail(saved.Message ?? $"The {what} request could not be created.");
            }

            _logger.LogInformation("{Kind} {Application} of licence {Number} started by {User}", kind, applicationId, licence.LicenceNumber, userId);
            return Result<RenewalApplicationDto>.Succeed(ToDto(licence, applicationId, last.FormDefinitionId, null, continued: false),
                kind == LicenceAmendmentKind.Extension
                    ? "The extension request is ready: say until when, and submit it."
                    : "The change request is ready: change the details you may change and submit it.");
        }

        public async Task<IReadOnlyDictionary<string, ApplicationLicenceInfoDto>> GetListInfoAsync(IReadOnlyCollection<string> applicationIds, string userId)
        {
            var result = new Dictionary<string, ApplicationLicenceInfoDto>(StringComparer.OrdinalIgnoreCase);
            if (applicationIds.Count == 0)
                return result;

            var page = await _licensing.ListAsync(new LicenceQuery { SubjectIds = applicationIds.ToList(), PageSize = applicationIds.Count * 2 });
            if (page.Items.Count == 0)
                return result;
            var allSettings = await _licensing.ListSettingsAsync();
            var paymentOnly = allSettings
                .Where(s => s.RenewalMode == LicenceRenewalMode.PaymentOnly)
                .Select(s => s.ServiceCode)
                .ToHashSet(StringComparer.OrdinalIgnoreCase);
            var labels = allSettings.ToDictionary(s => s.ServiceCode, s => s.DocumentLabel ?? $"Download {s.Name}", StringComparer.OrdinalIgnoreCase);
            var bySettings = allSettings.ToDictionary(s => s.ServiceCode, StringComparer.OrdinalIgnoreCase);

            // A renewal application shows the licence it renews until its own licence is recorded
            foreach (var licence in page.Items.Where(l => l.RenewalSubjectId != null && applicationIds.Contains(l.RenewalSubjectId)))
                result[licence.RenewalSubjectId!] = ToInfo(licence, userId, isRenewalApplication: true, paymentOnly.Contains(licence.ServiceCode));
            // A change request too
            foreach (var licence in page.Items.Where(l => l.AmendmentSubjectId != null && applicationIds.Contains(l.AmendmentSubjectId)))
            {
                var info = ToInfo(licence, userId, isRenewalApplication: false, paymentOnly: false);
                info.IsAmendmentApplication = licence.AmendmentKind != LicenceAmendmentKind.Extension;
                info.IsExtensionApplication = licence.AmendmentKind == LicenceAmendmentKind.Extension;
                info.CanRenew = false;
                result[licence.AmendmentSubjectId!] = info;
            }
            foreach (var licence in page.Items.Where(l => applicationIds.Contains(l.SubjectId)))
            {
                var info = ToInfo(licence, userId, isRenewalApplication: false, paymentOnly.Contains(licence.ServiceCode));
                info.CanAmend = CanAmend(licence, userId, bySettings.GetValueOrDefault(licence.ServiceCode));
                info.CanExtend = CanExtend(licence, userId, bySettings.GetValueOrDefault(licence.ServiceCode));
                result[licence.SubjectId] = info;
            }
            foreach (var info in result.Values)
            {
                var owner = page.Items.FirstOrDefault(l => l.Id == info.LicenceId);
                info.DocumentLabel = owner != null && labels.TryGetValue(owner.ServiceCode, out var label) ? label : $"Download {info.Name}";
                // Officers of the application still get it; LicenceDocumentService checks again on download
                info.CanDownload = owner == null || owner.HolderUserId != userId
                    || (bySettings.GetValueOrDefault(owner.ServiceCode)?.ApplicantCanDownload ?? true);
            }
            return result;
        }

        /// <summary>Request change is offered (ATOGRegistration.Licensing checks it again when it is pressed).</summary>
        private static bool CanAmend(LicenceDto licence, string userId, LicenceSettingsDto? settings) =>
            settings is { IsActive: true, AmendmentsAllowed: true } && licence.HolderUserId == userId && licence.Status == LicenceStatus.Active
            && (licence.ValidTo == null || licence.ValidTo.Value.Date >= DateTime.Today)
            && licence.AmendmentSubjectId == null && licence.RenewalSubjectId == null
            && (settings.AmendmentWhileRenewalDue || !licence.Renewal.CanRenew);

        /// <summary>Request extension is offered (ATOGRegistration.Licensing checks it again when it is pressed).</summary>
        private static bool CanExtend(LicenceDto licence, string userId, LicenceSettingsDto? settings) =>
            settings is { IsActive: true, ExtensionsAllowed: true } && licence.HolderUserId == userId && licence.Status == LicenceStatus.Active
            && licence.ValidTo != null && licence.ValidTo.Value.Date >= DateTime.Today
            && licence.AmendmentSubjectId == null && licence.RenewalSubjectId == null
            && (settings.ExtensionMaxCount == null || licence.ExtensionCount < settings.ExtensionMaxCount);

        private static ApplicationLicenceInfoDto ToInfo(LicenceDto licence, string userId, bool isRenewalApplication, bool paymentOnly) => new()
        {
            LicenceId = licence.Id,
            Name = licence.Name,
            LicenceNumber = licence.LicenceNumber,
            ValidTo = licence.ValidTo,
            RenewalState = licence.Renewal.State.ToString(),
            Status = licence.Status.ToString(),
            CanRenew = !isRenewalApplication && licence.Renewal.CanRenew && licence.HolderUserId == userId,
            IsLate = licence.Renewal.IsLate,
            DaysLate = licence.Renewal.DaysLate,
            Reason = licence.Renewal.Reason,
            IsRenewalApplication = isRenewalApplication,
            RenewalApplicationId = licence.RenewalSubjectId,
            PaymentOnly = paymentOnly
        };

        private static RenewalApplicationDto ToDto(LicenceDto licence, string applicationId, string formDefinitionId, string? paymentPurpose, bool continued) => new()
        {
            ApplicationId = applicationId,
            FormDefinitionId = formDefinitionId,
            PaymentPurpose = paymentPurpose,
            LicenceNumber = licence.LicenceNumber,
            IsLate = licence.Renewal.IsLate,
            DaysLate = licence.Renewal.DaysLate,
            Continued = continued
        };

        private async Task<SavedSubmission?> LatestSubmissionAsync(string applicationId) =>
            await _context.utblFormBuilderFormSubmissions.AsNoTracking()
                .Where(s => s.ApplicationId == applicationId)
                .OrderByDescending(s => s.LastModifiedOn ?? s.SubmittedOn)
                .Select(s => new SavedSubmission(s.Id, s.FormDefinitionId, s.DataJson))
                .FirstOrDefaultAsync();

        private static Dictionary<string, object> Parse(string? dataJson) =>
            JsonSerializer.Deserialize<Dictionary<string, object>>(string.IsNullOrWhiteSpace(dataJson) ? "{}" : dataJson) ?? new();

        private sealed record SavedSubmission(string Id, string FormDefinitionId, string? DataJson);
    }

    /// <summary>
    /// Stamps the renewal fields on every save of an application's form, so neither the Condition step nor the late
    /// fee depends on what the browser sent. A renewal application (registered by the Renew button) gets
    /// isRenewal = true, renewalLicenceNumber and renewalDaysLate (days after the old expiry, worked out until it is
    /// first submitted and kept from then on). Other applications of a service with licence rules get false / 0, so
    /// Conditions and fee lines always find the fields; any other form loses them.
    /// </summary>
    public class RenewalFormData : IRenewalFormData
    {
        private readonly ILicensingService _licensing;
        private readonly IWorkflowServiceCatalog _services;
        private readonly ApplicationDbContext _context;
        private readonly ILogger<RenewalFormData> _logger;

        public RenewalFormData(ILicensingService licensing, IWorkflowServiceCatalog services, ApplicationDbContext context, ILogger<RenewalFormData> logger)
        {
            _licensing = licensing;
            _services = services;
            _context = context;
            _logger = logger;
        }

        public async Task ApplyAsync(string? applicationId, string formDefinitionId, Dictionary<string, object> formData)
        {
            try
            {
                var renews = string.IsNullOrWhiteSpace(applicationId) ? null : await _licensing.GetRenewedByAsync(applicationId);
                foreach (var key in RenewalFormKeys.All)
                    formData.Remove(key);

                var amends = renews == null && !string.IsNullOrWhiteSpace(applicationId) ? await _licensing.GetAmendedByAsync(applicationId) : null;
                if (renews != null)
                {
                    formData[RenewalFormKeys.IsRenewal] = true;
                    formData[RenewalFormKeys.LicenceNumber] = renews.LicenceNumber;
                    formData[RenewalFormKeys.DaysLate] = await DaysLateAsync(applicationId!, renews);
                    if (renews.Values is { Count: > 0 } values)
                        formData[RenewalFormKeys.LicenceValues] = values;
                }
                else if (amends is { AmendmentKind: LicenceAmendmentKind.Extension })
                {
                    formData[RenewalFormKeys.IsRenewal] = false;
                    formData[RenewalFormKeys.DaysLate] = 0;
                    formData[RenewalFormKeys.IsExtension] = true;
                    formData[RenewalFormKeys.ExtensionLicenceNumber] = amends.LicenceNumber;
                    if (amends.ValidTo != null)
                        formData[RenewalFormKeys.ExtensionCurrentValidTo] = amends.ValidTo.Value.ToString("yyyy-MM-dd");
                    if ((await _licensing.GetSettingsAsync(amends.ServiceCode))?.ExtensionMaxDays is { } most)
                        formData[RenewalFormKeys.ExtensionMaxDays] = most;
                }
                else if (amends != null)
                {
                    formData[RenewalFormKeys.IsRenewal] = false;
                    formData[RenewalFormKeys.DaysLate] = 0;
                    formData[RenewalFormKeys.IsAmendment] = true;
                    formData[RenewalFormKeys.AmendmentLicenceNumber] = amends.LicenceNumber;
                    formData[RenewalFormKeys.IsExtension] = false;
                }
                else if (await ContinuedLicenceAsync(formDefinitionId, formData) is { } continued)
                {
                    // The earlier number entered is a licence in the records: this application continues it
                    formData[RenewalFormKeys.IsRenewal] = true;
                    formData[RenewalFormKeys.EarlierLicenceFound] = true;
                    formData[RenewalFormKeys.LicenceNumber] = continued.LicenceNumber;
                    formData[RenewalFormKeys.DaysLate] = string.IsNullOrWhiteSpace(applicationId) ? continued.Renewal.DaysLate : await DaysLateAsync(applicationId, continued);
                    formData[RenewalFormKeys.IsExtension] = false;
                    if (continued.Values is { Count: > 0 } values)
                        formData[RenewalFormKeys.LicenceValues] = values;
                }
                else if (await IssuesLicencesAsync(formDefinitionId))
                {
                    formData[RenewalFormKeys.IsRenewal] = false;
                    formData[RenewalFormKeys.DaysLate] = 0;
                    formData[RenewalFormKeys.IsExtension] = false;
                    formData[RenewalFormKeys.EarlierLicenceFound] = false;
                }

                // What the holder may not change comes back from the licence's application (for a change, by the types chosen)
                if ((renews ?? amends) is { } licence && await EditableAsync(applicationId!, licence, amends != null, formData) is { } editable)
                    await KeepLockedAsync(licence, editable, formData);
            }
            catch (Exception ex)
            {
                // Licensing unavailable (e.g. its tables not created yet): the form is saved as sent
                _logger.LogError(ex, "Renewal fields could not be set on application {ApplicationId}", applicationId);
            }
        }

        /// <summary>Today's days late while the renewal is a draft; once submitted, the value it was submitted with.</summary>
        private async Task<int> DaysLateAsync(string applicationId, LicenceDto renews)
        {
            var status = await _context.utblFormBuilderApplications.AsNoTracking()
                .Where(a => a.Id == applicationId).Select(a => (ApplicationStatus?)a.Status).FirstOrDefaultAsync();
            if (renews.Status == LicenceStatus.Active && status is null or ApplicationStatus.Draft or ApplicationStatus.PaymentPending)
                return renews.Renewal.DaysLate;

            var saved = await _context.utblFormBuilderFormSubmissions.AsNoTracking()
                .Where(s => s.ApplicationId == applicationId)
                .OrderByDescending(s => s.LastModifiedOn ?? s.SubmittedOn)
                .Select(s => s.DataJson)
                .FirstOrDefaultAsync();
            if (!string.IsNullOrWhiteSpace(saved))
            {
                using var document = JsonDocument.Parse(saved);
                if (document.RootElement.ValueKind == JsonValueKind.Object
                    && document.RootElement.TryGetProperty(RenewalFormKeys.DaysLate, out var value)
                    && value.ValueKind == JsonValueKind.Number && value.TryGetInt32(out var days))
                    return days;
            }
            return renews.Status == LicenceStatus.Active ? renews.Renewal.DaysLate : 0;
        }

        public async Task<string?> LockSchemaAsync(string? applicationId, string? schemaJson)
        {
            if (string.IsNullOrWhiteSpace(applicationId) || string.IsNullOrWhiteSpace(schemaJson))
                return schemaJson;
            try
            {
                var renews = await _licensing.GetRenewedByAsync(applicationId);
                var amends = renews == null ? await _licensing.GetAmendedByAsync(applicationId) : null;
                if ((renews ?? amends) is not { } licence || await EditableAsync(applicationId, licence, amends != null) is not { } editable)
                    return schemaJson;
                if (System.Text.Json.Nodes.JsonNode.Parse(schemaJson) is not System.Text.Json.Nodes.JsonObject schema)
                    return schemaJson;
                LicenceFormLocks.Lock(schema, editable);
                // A change request with types of change: each type's questions open when it is chosen
                if (amends != null && amends.AmendmentKind != LicenceAmendmentKind.Extension
                    && await _licensing.GetSettingsAsync(amends.ServiceCode) is { AmendmentTypeField: { Length: > 0 } typeField, AmendmentTypes.Count: > 0 } settings)
                {
                    var always = LicenceFormLocks.Fields(settings.AmendmentFields);
                    var byField = new Dictionary<string, List<string>>(StringComparer.Ordinal);
                    foreach (var type in settings.AmendmentTypes)
                        foreach (var field in LicenceFormLocks.Fields(type.Fields).Where(f => !always.Contains(f) && f != typeField))
                            (byField.TryGetValue(field, out var list) ? list : byField[field] = new List<string>()).Add(type.Value);
                    LicenceFormLocks.OpenWhen(schema, typeField, byField);
                }
                return schema.ToJsonString();
            }
            catch (Exception ex) when (ex is JsonException or InvalidOperationException)
            {
                _logger.LogError(ex, "The form of application {ApplicationId} could not be locked", applicationId);
                return schemaJson;
            }
        }

        /// <summary>
        /// The questions the holder may change in a renewal / change request while they edit it (Draft, Returned);
        /// null when every question may change or an officer is editing.
        /// </summary>
        private async Task<IReadOnlySet<string>?> EditableAsync(string applicationId, LicenceDto licence, bool amendment, Dictionary<string, object>? answers = null)
        {
            var settings = await _licensing.GetSettingsAsync(licence.ServiceCode);
            var fields = LicenceFormLocks.Fields(!amendment ? settings?.RenewalEditableFields
                : licence.AmendmentKind == LicenceAmendmentKind.Extension ? settings?.ExtensionFields : settings?.AmendmentFields);
            // Types of change: the type question, and the questions of the types chosen (on opening: of every type,
            // each opened by its type on the form)
            if (amendment && licence.AmendmentKind != LicenceAmendmentKind.Extension
                && settings is { AmendmentTypeField: { Length: > 0 } typeField, AmendmentTypes.Count: > 0 })
            {
                var chosen = answers == null ? null
                    : LicenceFormLocks.Chosen(answers.GetValueOrDefault(typeField)).ToHashSet(StringComparer.OrdinalIgnoreCase);
                var open = new HashSet<string>(fields, StringComparer.Ordinal) { typeField };
                foreach (var type in settings.AmendmentTypes.Where(t => chosen == null || chosen.Contains(t.Value)))
                    open.UnionWith(LicenceFormLocks.Fields(type.Fields));
                fields = open;
            }
            if (fields.Count == 0)
                return null;
            var status = await _context.utblFormBuilderApplications.AsNoTracking()
                .Where(a => a.Id == applicationId).Select(a => (ApplicationStatus?)a.Status).FirstOrDefaultAsync();
            return status is null or ApplicationStatus.Draft or ApplicationStatus.PaymentPending or ApplicationStatus.Returned ? fields : null;
        }

        /// <summary>Puts back the answers of the licence's application for every question the holder may not change.</summary>
        private async Task KeepLockedAsync(LicenceDto licence, IReadOnlySet<string> editable, Dictionary<string, object> formData)
        {
            var source = await _context.utblFormBuilderFormSubmissions.AsNoTracking()
                .Where(s => s.ApplicationId == licence.SubjectId)
                .OrderByDescending(s => s.LastModifiedOn ?? s.SubmittedOn)
                .Select(s => s.DataJson)
                .FirstOrDefaultAsync();
            if (string.IsNullOrWhiteSpace(source))
                return;
            var original = JsonSerializer.Deserialize<Dictionary<string, object>>(source) ?? new();
            foreach (var key in formData.Keys.ToList())
            {
                if (!LicenceFormLocks.IsLocked(key, editable))
                    continue;
                if (original.TryGetValue(key, out var value))
                    formData[key] = value;
                else
                    formData.Remove(key);
            }
            foreach (var (key, value) in original.Where(o => !formData.ContainsKey(o.Key) && LicenceFormLocks.IsLocked(o.Key, editable)))
                formData[key] = value;
        }

        /// <summary>
        /// The licence in the records whose number the application entered in the service's "earlier licence number"
        /// question (imported from the old records, or issued here); null when none or not answered.
        /// </summary>
        private async Task<LicenceDto?> ContinuedLicenceAsync(string formDefinitionId, Dictionary<string, object> formData)
        {
            var service = await _services.FindForFormAsync(formDefinitionId);
            if (service == null)
                return null;
            var settings = await _licensing.GetSettingsAsync(service.Code);
            if (settings is not { IsActive: true } || string.IsNullOrWhiteSpace(settings.ExistingNumberField)
                || !formData.TryGetValue(settings.ExistingNumberField.Trim(), out var answer))
                return null;
            var number = answer is JsonElement { ValueKind: JsonValueKind.String } text ? text.GetString() : answer?.ToString();
            return string.IsNullOrWhiteSpace(number) ? null : await _licensing.FindEarlierAsync(service.Code, number.Trim());
        }

        private async Task<bool> IssuesLicencesAsync(string formDefinitionId)
        {
            var service = await _services.FindForFormAsync(formDefinitionId);
            if (service == null)
                return false;
            var settings = await _licensing.GetSettingsAsync(service.Code);
            return settings is { IsActive: true } && settings.ValidityKind != LicenceValidityKind.None;
        }
    }
}
