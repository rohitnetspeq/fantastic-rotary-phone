using System.Text.Json;
using System.Text.Json.Nodes;
using ATOGRegistration.Licensing.Models.Enums;

namespace ATOGRegistration.Licensing.Models.Dtos
{
    public enum LicensingErrorCode
    {
        None = 0,
        Validation = 1,
        NotFound = 2,
        InvalidState = 3,
        Conflict = 4
    }

    public class LicensingResult
    {
        public bool Success { get; init; }
        public string? Message { get; init; }
        public LicensingErrorCode ErrorCode { get; init; }

        public static LicensingResult Ok(string? message = null) => new() { Success = true, Message = message };
        public static LicensingResult Fail(LicensingErrorCode code, string message) => new() { ErrorCode = code, Message = message };
    }

    public class LicensingResult<T> : LicensingResult
    {
        public T? Data { get; init; }

        public static LicensingResult<T> Ok(T data, string? message = null) => new() { Success = true, Data = data, Message = message };
        public static new LicensingResult<T> Fail(LicensingErrorCode code, string message) => new() { ErrorCode = code, Message = message };
    }

    internal sealed class LicensingException : Exception
    {
        public LicensingException(LicensingErrorCode code, string message) : base(message) => Code = code;
        public LicensingErrorCode Code { get; }
    }

    /// <summary>A service's licence rules (see utblLicSettings).</summary>
    public class LicenceSettingsDto
    {
        public int? Id { get; set; }
        public string ServiceCode { get; set; } = string.Empty;
        public string Name { get; set; } = string.Empty;
        public LicenceIssueOn IssueOn { get; set; } = LicenceIssueOn.FinalApproval;
        public string NumberPattern { get; set; } = "{service}/{year}/{seq:5}";
        public LicenceValidityKind ValidityKind { get; set; }
        public int? DurationValue { get; set; }
        public LicenceDurationUnit? DurationUnit { get; set; }
        public int? FixedEndMonth { get; set; }
        public int? FixedEndDay { get; set; }
        public int? ShortPeriodDays { get; set; }
        public string? ValidFromField { get; set; }
        public string? ValidToField { get; set; }
        public string? DurationField { get; set; }
        public List<ValidityRule> ValidityRules { get; set; } = new();
        public int? MaxValidDays { get; set; }
        public int? RenewalOpensDaysBefore { get; set; }
        public int GraceDays { get; set; }
        public bool RenewableAfterGrace { get; set; }

        /// <summary>Renewal opens on day RenewalOpensOnDay (default 1) of the month N months before the expiry month.</summary>
        public int? RenewalOpensMonthsBefore { get; set; }
        public int? RenewalOpensOnDay { get; set; }

        /// <summary>The grace period ends on day GraceEndsOnDay (default the last) of the month N months after the expiry month.</summary>
        public int? GraceMonths { get; set; }
        public int? GraceEndsOnDay { get; set; }
        public LicenceRenewalStart RenewalStart { get; set; } = LicenceRenewalStart.OldExpiry;
        public LicenceRenewalMode RenewalMode { get; set; } = LicenceRenewalMode.SameForm;
        public string? RenewalFormId { get; set; }
        public string? RenewalFeePurpose { get; set; }
        public string? ReminderDays { get; set; }
        public string? IssueFeePurpose { get; set; }
        public LicenceNumbering RenewalNumbering { get; set; } = LicenceNumbering.New;
        public string? RenewalEditableFields { get; set; }
        public bool AmendmentsAllowed { get; set; }
        public string? AmendmentFields { get; set; }
        public bool AmendmentWhileRenewalDue { get; set; }

        /// <summary>The question with the type of change, and the questions each type opens.</summary>
        public string? AmendmentTypeField { get; set; }
        public List<AmendmentType> AmendmentTypes { get; set; } = new();
        public bool ExtensionsAllowed { get; set; }
        public string? ExtensionFields { get; set; }
        public string? ExtensionToField { get; set; }
        public string? ExtensionDaysField { get; set; }
        public int? ExtensionMaxDays { get; set; }
        public string? ExtensionMaxField { get; set; }
        public int? ExtensionMaxCount { get; set; }

        /// <summary>Only licences with these answers may be extended, with these limits (the first that holds wins); see utblLicSettings.</summary>
        public List<ExtensionRule> ExtensionRules { get; set; } = new();
        public string? ExistingNumberField { get; set; }
        public LicenceNumbering EarlierNumbering { get; set; } = LicenceNumbering.Keep;
        public LicenceNumbering MigratedNumbering { get; set; } = LicenceNumbering.Keep;
        public bool EarlierMustMatchRecords { get; set; }
        public string? ReformatPattern { get; set; }
        public string? OldSerialPattern { get; set; }

        /// <summary>Values carried from one version to the next (e.g. the renewal amount).</summary>
        public List<CarriedValue> CarriedValues { get; set; } = new();
        public string? DocumentView { get; set; }
        public string? DocumentPageSize { get; set; }
        public bool DocumentLandscape { get; set; }
        public string? DocumentLabel { get; set; }

        /// <summary>The holder may download the document (otherwise officers of the application and administrators only).</summary>
        public bool ApplicantCanDownload { get; set; } = true;

        /// <summary>Action: the workflow button that records the licence.</summary>
        public string? IssueActionKey { get; set; }

        /// <summary>A designed template (Admin → Licences → Templates) instead of a view.</summary>
        public string? TemplateCode { get; set; }

        /// <summary>Another title or template chosen by an answer (the first that holds).</summary>
        public List<DocumentVariant> Variants { get; set; } = new();
        public bool IsActive { get; set; } = true;
    }

    /// <summary>
    /// Records the licence of an application (idempotent: the application's licence when it has one). A registered
    /// renewal application (StartRenewal) renews its licence. Number: given by the host, else from the pattern.
    /// </summary>
    public class IssueLicenceRequest
    {
        public string ServiceCode { get; set; } = string.Empty;
        public string SubjectId { get; set; } = string.Empty;
        public string? SubjectNumber { get; set; }
        public string HolderUserId { get; set; } = string.Empty;

        /// <summary>The host's own number (e.g. from its records); null: from the service's pattern.</summary>
        public string? LicenceNumber { get; set; }

        /// <summary>
        /// The number of an earlier licence the applicant entered (utblLicSettings.ExistingNumberField): continued when
        /// it is in the records, otherwise kept, rewritten or replaced as the service says.
        /// </summary>
        public string? EarlierNumber { get; set; }

        /// <summary>When it is issued (default now); the validity starts on that day.</summary>
        public DateTime? IssuedOn { get; set; }

        /// <summary>What the document prints, as the host builds it (JSON); kept with the licence.</summary>
        public string? SnapshotJson { get; set; }
    }

    public class LicenceDto
    {
        public Guid Id { get; set; }
        public string ServiceCode { get; set; } = string.Empty;
        public string Name { get; set; } = string.Empty;
        public string SubjectId { get; set; } = string.Empty;
        public string? SubjectNumber { get; set; }
        public string LicenceNumber { get; set; } = string.Empty;
        public string HolderUserId { get; set; } = string.Empty;
        public DateTime IssuedOn { get; set; }
        public DateTime ValidFrom { get; set; }
        public DateTime? ValidTo { get; set; }
        public LicenceStatus Status { get; set; }
        public string? RevokedReason { get; set; }
        public Guid? PreviousLicenceId { get; set; }
        public Guid? RenewedByLicenceId { get; set; }
        public string? RenewalSubjectId { get; set; }

        /// <summary>1, then +1 for each renewal keeping the number and each change; the change request in progress.</summary>
        public int Version { get; set; } = 1;
        public string? AmendmentSubjectId { get; set; }
        public Guid? AmendedByLicenceId { get; set; }

        /// <summary>The request in progress is a change or an extension; extensions granted this term.</summary>
        public LicenceAmendmentKind? AmendmentKind { get; set; }
        public int ExtensionCount { get; set; }

        /// <summary>
        /// Request extension for this licence by the service's rules and its answers (extension rules): allowed, and the
        /// longest extension (days) and most extensions that apply. The state (expiry, a request in progress) is not checked.
        /// </summary>
        public bool ExtensionAllowed { get; set; }
        public int? ExtensionMaxDays { get; set; }
        public int? ExtensionMaxCount { get; set; }

        /// <summary>The template or view chosen when it was recorded (a variant's, else the service's). Name is the title chosen.</summary>
        public string? TemplateCode { get; set; }
        public string? DocumentView { get; set; }

        /// <summary>The number it had before (old system, or the earlier version's when it changed).</summary>
        public string? EarlierNumber { get; set; }

        /// <summary>Imported from the old records; HolderName is who it was issued to.</summary>
        public bool IsImported { get; set; }
        public string? HolderName { get; set; }

        /// <summary>The carried values of this version (e.g. renewalAmount).</summary>
        public JsonObject? Values { get; set; }

        /// <summary>Where it stands for renewal today.</summary>
        public RenewalStatusDto Renewal { get; set; } = new();
    }

    /// <summary>Whether a licence can be renewed on a day, and if late, by how many days (for the late fee).</summary>
    public class RenewalStatusDto
    {
        public Guid LicenceId { get; set; }
        public string LicenceNumber { get; set; } = string.Empty;
        public LicenceRenewalState State { get; set; } = LicenceRenewalState.NotRenewable;
        public bool CanRenew { get; set; }

        /// <summary>Why it cannot be renewed now (or when renewal opens).</summary>
        public string? Reason { get; set; }
        public DateTime? ValidTo { get; set; }
        public DateTime? OpensOn { get; set; }
        public DateTime? GraceEndsOn { get; set; }

        /// <summary>After expiry: renewing now is late; DaysLate days after the expiry date.</summary>
        public bool IsLate { get; set; }
        public int DaysLate { get; set; }

        /// <summary>The renewal application in progress.</summary>
        public string? RenewalSubjectId { get; set; }

        internal RenewalStatusDto Not(string reason)
        {
            State = LicenceRenewalState.NotRenewable;
            CanRenew = false;
            Reason = reason;
            return this;
        }
    }

    /// <summary>A reminder due today: the licence expires in <see cref="DaysBefore"/> days.</summary>
    public class LicenceReminder
    {
        public LicenceDto Licence { get; set; } = new();
        public int DaysBefore { get; set; }
    }

    public class LicenceQuery
    {
        public string? ServiceCode { get; set; }
        public string? HolderUserId { get; set; }

        /// <summary>Licence number or application number.</summary>
        public string? Search { get; set; }
        public LicenceRenewalState? RenewalState { get; set; }

        /// <summary>Only the licences issued for these applications, or being renewed by one of them.</summary>
        public List<string>? SubjectIds { get; set; }
        public int Page { get; set; } = 1;
        public int PageSize { get; set; } = 25;
    }

    public class LicencePage
    {
        public List<LicenceDto> Items { get; set; } = new();
        public int Total { get; set; }
        public int Page { get; set; }
        public int PageSize { get; set; }
    }
}
