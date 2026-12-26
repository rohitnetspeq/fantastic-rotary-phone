using ATOGRegistration.Licensing.Models.Enums;

namespace ATOGRegistration.Licensing.Models.Dtos
{
    /// <summary>
    /// A condition on the application, read from the snapshot: <see cref="Field"/> is a form answer ("certificateType",
    /// "data.address.district"), an officer report's answer ("reports.&lt;form&gt;.result") or an application value
    /// ("applicationType"). It holds when the answer is one of <see cref="Values"/> (case-insensitive; for a list
    /// answer, when any item is), or, with no values, when it is answered at all.
    /// </summary>
    public class DocumentRule
    {
        public string Field { get; set; } = string.Empty;
        public List<string> Values { get; set; } = new();

        /// <summary>Holds when the answer is NOT one of the values (or, with no values, not answered).</summary>
        public bool Not { get; set; }
    }

    /// <summary>A title and / or template used instead of the default when its condition holds (e.g. EC or NEC).</summary>
    public class DocumentVariant : DocumentRule
    {
        public string? Name { get; set; }
        public string? TemplateCode { get; set; }
        public string? DocumentView { get; set; }
    }

    /// <summary>A period used when its condition holds (e.g. category Drone: 15 days), from the validity's start.</summary>
    public class ValidityRule : DocumentRule
    {
        public int DurationValue { get; set; }
        public LicenceDurationUnit DurationUnit { get; set; } = LicenceDurationUnit.Days;
    }

    /// <summary>
    /// Licences with these answers (e.g. their type) may be extended, with these limits instead of the service's
    /// (blank: the service's).
    /// </summary>
    public class ExtensionRule : DocumentRule
    {
        public int? MaxDays { get; set; }
        public string? MaxField { get; set; }
        public int? MaxCount { get; set; }
    }

    public class DocumentTemplateDto
    {
        public int? Id { get; set; }
        public string Code { get; set; } = string.Empty;
        public string Name { get; set; } = string.Empty;
        public string Body { get; set; } = string.Empty;
        public string? Css { get; set; }
        public string? PageSize { get; set; }
        public bool Landscape { get; set; }
        public bool IsActive { get; set; } = true;
        public DateTime? LastModifiedOn { get; set; }
    }

    /// <summary>A document a service issues (see utblLicDocumentType).</summary>
    public class DocumentTypeDto
    {
        public int? Id { get; set; }
        public string ServiceCode { get; set; } = string.Empty;
        public string Key { get; set; } = string.Empty;
        public string Name { get; set; } = string.Empty;
        public int SortOrder { get; set; }
        public LicenceIssueOn IssueOn { get; set; } = LicenceIssueOn.WithLicence;
        public string? IssueFeePurpose { get; set; }
        public string? IssueActionKey { get; set; }
        public DocumentRule? Condition { get; set; }
        public DocumentNumbering Numbering { get; set; } = DocumentNumbering.Own;
        public string? NumberPattern { get; set; }
        public LicenceValidityKind ValidityKind { get; set; } = LicenceValidityKind.SameAsLicence;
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
        public string? TemplateCode { get; set; }
        public string? DocumentView { get; set; }
        public List<DocumentVariant> Variants { get; set; } = new();
        public string? PageSize { get; set; }
        public bool Landscape { get; set; }
        public string? DownloadLabel { get; set; }
        public bool ApplicantCanDownload { get; set; } = true;
        public bool IsActive { get; set; } = true;
    }

    /// <summary>
    /// Issues the documents of an application due at one of <see cref="Moments"/> (idempotent: each document type once
    /// per application). Action: <see cref="ActionKey"/> is the button taken; FeePaid: <see cref="FeePurpose"/> the fee.
    /// </summary>
    public class IssueDocumentsRequest
    {
        public string ServiceCode { get; set; } = string.Empty;
        public string SubjectId { get; set; } = string.Empty;
        public string? SubjectNumber { get; set; }
        public string HolderUserId { get; set; } = string.Empty;
        public List<LicenceIssueOn> Moments { get; set; } = new();
        public string? ActionKey { get; set; }
        public string? FeePurpose { get; set; }
        public DateTime? IssuedOn { get; set; }

        /// <summary>What the documents print (the host's snapshot, as for licences); conditions and variants read it.</summary>
        public string? SnapshotJson { get; set; }
    }

    public class IssuedDocumentDto
    {
        public Guid Id { get; set; }
        public string ServiceCode { get; set; } = string.Empty;
        public string DocumentKey { get; set; } = string.Empty;
        public string SubjectId { get; set; } = string.Empty;
        public string? SubjectNumber { get; set; }
        public string HolderUserId { get; set; } = string.Empty;
        public Guid? LicenceId { get; set; }
        public string? Number { get; set; }
        public string Title { get; set; } = string.Empty;
        public string? TemplateCode { get; set; }
        public string? DocumentView { get; set; }
        public DateTime IssuedOn { get; set; }
        public DateTime ValidFrom { get; set; }
        public DateTime? ValidTo { get; set; }
        public LicenceStatus Status { get; set; }
        public string? RevokedReason { get; set; }

        /// <summary>Active, not expired, and its licence (if any) not revoked.</summary>
        public bool IsValid { get; set; }

        /// <summary>From its document type: the button text, who may download it, the page.</summary>
        public string DownloadLabel { get; set; } = string.Empty;
        public bool ApplicantCanDownload { get; set; } = true;
        public string? PageSize { get; set; }
        public bool Landscape { get; set; }
        public int SortOrder { get; set; }
    }

    public class DocumentQuery
    {
        public string? ServiceCode { get; set; }

        /// <summary>Document number, application number or title.</summary>
        public string? Search { get; set; }
        public int Page { get; set; } = 1;
        public int PageSize { get; set; } = 25;
    }

    public class DocumentPage
    {
        public List<IssuedDocumentDto> Items { get; set; } = new();
        public int Total { get; set; }
        public int Page { get; set; }
        public int PageSize { get; set; }
    }
}
