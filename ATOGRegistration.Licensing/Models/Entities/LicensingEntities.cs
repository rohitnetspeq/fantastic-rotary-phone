using ATOGRegistration.Licensing.Models.Enums;

namespace ATOGRegistration.Licensing.Models.Entities
{
    /// <summary>A service's licence / certificate rules: numbering, when it is recorded, validity and renewal.</summary>
    public class utblLicSettings : IValidityRule
    {
        public int Id { get; set; }

        /// <summary>The service (application type) code, e.g. the workflow service code. One row per service.</summary>
        public string ServiceCode { get; set; } = string.Empty;

        /// <summary>What it is called, e.g. "Trade licence", "Residential certificate".</summary>
        public string Name { get; set; } = string.Empty;

        public LicenceIssueOn IssueOn { get; set; } = LicenceIssueOn.FinalApproval;

        /// <summary>
        /// Number pattern: text with {year} (calendar year), {fy} (financial year, e.g. 2026-27), {service}, {seq} or
        /// {seq:5} (running number, zero-padded; it restarts with each {year} / {fy}). Default "{service}/{year}/{seq:5}".
        /// </summary>
        public string NumberPattern { get; set; } = "{service}/{year}/{seq:5}";

        public LicenceValidityKind ValidityKind { get; set; } = LicenceValidityKind.None;

        /// <summary>Duration: how many <see cref="DurationUnit"/>.</summary>
        public int? DurationValue { get; set; }
        public LicenceDurationUnit? DurationUnit { get; set; }

        /// <summary>FixedDate: the day it ends every year, e.g. 3 / 31 for 31 March.</summary>
        public int? FixedEndMonth { get; set; }
        public int? FixedEndDay { get; set; }

        /// <summary>
        /// FixedDate: issued fewer than this many days before the end date, it is valid until the following year's end
        /// date instead (e.g. issued on 20 March: valid to 31 March of next year). Null: always the next end date.
        /// </summary>
        public int? ShortPeriodDays { get; set; }

        /// <summary>FromAnswers: the date answer the validity starts on (empty: the day it is issued).</summary>
        public string? ValidFromField { get; set; }

        /// <summary>FromAnswers: the date answer that is the last valid day, or the number answer of how long (DurationUnit).</summary>
        public string? ValidToField { get; set; }
        public string? DurationField { get; set; }

        /// <summary>A period per answer (JSON list of ValidityRule: condition + period; the first that holds wins over the kind).</summary>
        public string? ValidityRulesJson { get; set; }

        /// <summary>The longest validity in days (caps answers and rules); null: no limit.</summary>
        public int? MaxValidDays { get; set; }

        /// <summary>Renewal can be applied for this many days before it expires. Null: any time before it expires.</summary>
        public int? RenewalOpensDaysBefore { get; set; }

        /// <summary>Days after expiry in which it can still be renewed (with the late fee). 0: none.</summary>
        public int GraceDays { get; set; }

        /// <summary>After the grace period: true still renewable (late fee), false a new application is needed.</summary>
        public bool RenewableAfterGrace { get; set; }

        /// <summary>
        /// Calendar rule for opening renewal (wins over <see cref="RenewalOpensDaysBefore"/>): on day
        /// <see cref="RenewalOpensOnDay"/> (default 1) of the month N months before the expiry month, e.g. 2 → 1 January
        /// for a 31 March expiry.
        /// </summary>
        public int? RenewalOpensMonthsBefore { get; set; }
        public int? RenewalOpensOnDay { get; set; }

        /// <summary>
        /// Calendar rule for the grace period (wins over <see cref="GraceDays"/>): it ends on day
        /// <see cref="GraceEndsOnDay"/> (default: the last day) of the month N months after the expiry month.
        /// </summary>
        public int? GraceMonths { get; set; }
        public int? GraceEndsOnDay { get; set; }

        public LicenceRenewalStart RenewalStart { get; set; } = LicenceRenewalStart.OldExpiry;

        public LicenceRenewalMode RenewalMode { get; set; } = LicenceRenewalMode.SameForm;

        /// <summary>RenewalForm: the form (utblFormBuilderFormDefinitions.Id, a GUID) the renewal is applied with.</summary>
        public string? RenewalFormId { get; set; }

        /// <summary>PaymentOnly: the payment purpose whose fee lines are the renewal fee (e.g. "renewal").</summary>
        public string? RenewalFeePurpose { get; set; }

        /// <summary>Days before expiry the holder is reminded, e.g. "30,7,1". Empty: no reminders.</summary>
        public string? ReminderDays { get; set; }

        /// <summary>FeePaid: the payment purpose whose payment records the licence (e.g. "licence-fee").</summary>
        public string? IssueFeePurpose { get; set; }

        /// <summary>Action: the key of the workflow button that records the licence (e.g. "issue").</summary>
        public string? IssueActionKey { get; set; }

        /// <summary>The number of a renewal: new, the same (the next version) or the old one rewritten (ReformatPattern).</summary>
        public LicenceNumbering RenewalNumbering { get; set; } = LicenceNumbering.New;

        /// <summary>Questions a renewal may change (comma-separated names); empty: all. The rest keep the licence's answers.</summary>
        public string? RenewalEditableFields { get; set; }

        /// <summary>
        /// The holder may ask to change the licence (Request change): one request at a time, the same form prefilled,
        /// only <see cref="AmendmentFields"/> editable (empty: all); approved, it becomes a new version with the same
        /// number and validity. <see cref="AmendmentWhileRenewalDue"/>: also while it can be renewed (otherwise the
        /// change goes with the renewal).
        /// </summary>
        public bool AmendmentsAllowed { get; set; }
        public string? AmendmentFields { get; set; }
        public bool AmendmentWhileRenewalDue { get; set; }

        /// <summary>
        /// Optional: the question where the holder chooses the type of change (one or several, e.g. name, premises,
        /// address), and per type the questions it opens (JSON [{ value, label, fields }]). A change request may then
        /// change <see cref="AmendmentFields"/> (e.g. the reason) and the questions of the types chosen.
        /// </summary>
        public string? AmendmentTypeField { get; set; }
        public string? AmendmentTypesJson { get; set; }

        /// <summary>
        /// The holder may ask to extend the licence before it expires (Request extension): an application of the same
        /// form with data.isExtension = true (route it to its own step with a Condition), only
        /// <see cref="ExtensionFields"/> editable. Approved, it is a new version with the same number and a later
        /// expiry: the date answer <see cref="ExtensionToField"/>, or the current expiry plus the days answer
        /// <see cref="ExtensionDaysField"/>; at most <see cref="ExtensionMaxDays"/> days (or the number answer
        /// <see cref="ExtensionMaxField"/>; the smaller wins) beyond the current expiry, at most
        /// <see cref="ExtensionMaxCount"/> times. <see cref="ExtensionRulesJson"/> (ExtensionRule list) limits this to
        /// licences with certain answers (e.g. their type): only a licence a rule holds for may be extended (no Request
        /// extension otherwise), with that rule's limits (blank: the ones above); no rules: every licence.
        /// </summary>
        public bool ExtensionsAllowed { get; set; }
        public string? ExtensionFields { get; set; }
        public string? ExtensionToField { get; set; }
        public string? ExtensionDaysField { get; set; }
        public int? ExtensionMaxDays { get; set; }
        public string? ExtensionMaxField { get; set; }
        public int? ExtensionMaxCount { get; set; }
        public string? ExtensionRulesJson { get; set; }

        /// <summary>
        /// Optional form question with the number of a licence issued before this system: when answered, the licence is
        /// recorded with that number (e.g. its first renewal here), instead of a new one.
        /// </summary>
        public string? ExistingNumberField { get; set; }

        /// <summary>
        /// A number entered in <see cref="ExistingNumberField"/> that is not in the records: kept (default), rewritten
        /// or replaced by a new number (kept as the earlier number).
        /// </summary>
        public LicenceNumbering EarlierNumbering { get; set; } = LicenceNumbering.Keep;

        /// <summary>
        /// A number entered that is a licence in the records (imported from the old system, or issued here): the
        /// application continues it (validity as a renewal, carried values), numbered this way.
        /// </summary>
        public LicenceNumbering MigratedNumbering { get; set; } = LicenceNumbering.Keep;

        /// <summary>A number entered must be in the records (all old licences were imported): another one is refused.</summary>
        public bool EarlierMustMatchRecords { get; set; }

        /// <summary>
        /// For Reformat: the new number from the earlier one, with {old}, {oldseq} / {oldseq:5} (its serial, see
        /// <see cref="OldSerialPattern"/>), {year}, {fy} and {service}; e.g. TL/{fy}/{oldseq}.
        /// </summary>
        public string? ReformatPattern { get; set; }

        /// <summary>Optional regular expression finding the serial in an earlier number (group "seq" or the first group); default its last digits.</summary>
        public string? OldSerialPattern { get; set; }

        /// <summary>
        /// Values carried from one licence version to the next (e.g. the renewal amount), as JSON [{ key, from, label }]:
        /// taken from the application (from: data.x, reports.form.x) when answered, otherwise kept from the earlier version.
        /// </summary>
        public string? CarriedValuesJson { get; set; }

        /// <summary>
        /// The document (PDF) the holder and officers download: the host's own Razor partial view for this service,
        /// e.g. ~/Views/Certificates/_pvTradeLicence.cshtml (empty: the host's standard certificate), its page size
        /// (A4, A3, A5, Letter, Legal) and orientation, and the download button's text.
        /// </summary>
        public string? DocumentView { get; set; }
        public string? DocumentPageSize { get; set; }
        public bool DocumentLandscape { get; set; }
        public string? DocumentLabel { get; set; }

        /// <summary>The holder may download the document (otherwise officers of the application and administrators only).</summary>
        public bool ApplicantCanDownload { get; set; } = true;

        /// <summary>A designed template (utblLicTemplates.Code) instead of a Razor view.</summary>
        public string? TemplateCode { get; set; }

        /// <summary>
        /// Another title or template chosen by an answer, e.g. Non-Encumbrance Certificate when data.encumbrance = "No"
        /// (JSON list of DocumentVariant; the first that holds wins). Chosen when the licence is recorded.
        /// </summary>
        public string? VariantsJson { get; set; }

        public bool IsActive { get; set; } = true;

        public string CreatedById { get; set; } = string.Empty;
        public DateTime CreatedOn { get; set; } = DateTime.UtcNow;
        public string? LastModifiedById { get; set; }
        public DateTime? LastModifiedOn { get; set; }
    }

    /// <summary>A licence / certificate issued for an application, or imported from the old records (IsImported).</summary>
    public class utblLicLicence
    {
        public Guid Id { get; set; } = Guid.NewGuid();
        public string ServiceCode { get; set; } = string.Empty;

        /// <summary>The application it was issued for (one licence per application).</summary>
        public string SubjectId { get; set; } = string.Empty;
        public string? SubjectNumber { get; set; }

        public string LicenceNumber { get; set; } = string.Empty;
        public string HolderUserId { get; set; } = string.Empty;

        public DateTime IssuedOn { get; set; } = DateTime.UtcNow;
        public string? IssuedById { get; set; }

        /// <summary>Validity dates (calendar days, inclusive). ValidTo null: it does not expire.</summary>
        public DateTime ValidFrom { get; set; }
        public DateTime? ValidTo { get; set; }

        public LicenceStatus Status { get; set; } = LicenceStatus.Active;
        public string? RevokedReason { get; set; }

        /// <summary>The licence this one renewed, and the one that renewed this.</summary>
        public Guid? PreviousLicenceId { get; set; }
        public Guid? RenewedByLicenceId { get; set; }

        /// <summary>
        /// What the document prints, fixed when it was recorded (the host's snapshot as JSON: the form's answers,
        /// approvals, fees paid), so later edits of the application do not change an issued licence.
        /// </summary>
        public string? SnapshotJson { get; set; }

        /// <summary>1 for a new licence; each renewal keeping the number and each change request adds one.</summary>
        public int Version { get; set; } = 1;

        /// <summary>The change request in progress (one at a time), and the version that replaced this one.</summary>
        public string? AmendmentSubjectId { get; set; }
        public DateTime? AmendmentStartedOn { get; set; }

        /// <summary>What the request in progress is: a change (validity kept) or an extension (expiry moved).</summary>
        public LicenceAmendmentKind? AmendmentKind { get; set; }

        /// <summary>Extensions granted in this term (a renewal starts again at 0).</summary>
        public int ExtensionCount { get; set; }
        public Guid? AmendedByLicenceId { get; set; }

        /// <summary>The renewal application in progress (started, not issued yet); one at a time.</summary>
        public string? RenewalSubjectId { get; set; }
        public DateTime? RenewalStartedOn { get; set; }

        /// <summary>The smallest "days before expiry" reminder already sent (reminders go out once each).</summary>
        public int? LastReminderDays { get; set; }

        /// <summary>The title, template and view chosen when it was recorded (a variant's; null: the service's).</summary>
        public string? Title { get; set; }
        public string? TemplateCode { get; set; }
        public string? DocumentView { get; set; }

        /// <summary>The number it had before (the old system's, or the earlier version's when the number changed).</summary>
        public string? EarlierNumber { get; set; }

        /// <summary>Imported from the old records (no application here); HolderName is who it was issued to.</summary>
        public bool IsImported { get; set; }
        public string? HolderName { get; set; }

        /// <summary>The carried values of this version (utblLicSettings.CarriedValuesJson), as a JSON object.</summary>
        public string? ValuesJson { get; set; }

        public DateTime CreatedOn { get; set; } = DateTime.UtcNow;
    }

    /// <summary>Running numbers per service and period ({year} / {fy}, or "all").</summary>
    public class utblLicSequence
    {
        public string ServiceCode { get; set; } = string.Empty;
        public string Period { get; set; } = string.Empty;
        public int LastValue { get; set; }
    }
}
