using ATOGRegistration.Licensing.Models.Enums;

namespace ATOGRegistration.Licensing.Models.Entities
{
    /// <summary>How long a licence or document is valid: the same rules for both.</summary>
    public interface IValidityRule
    {
        LicenceValidityKind ValidityKind { get; }
        int? DurationValue { get; }
        LicenceDurationUnit? DurationUnit { get; }
        int? FixedEndMonth { get; }
        int? FixedEndDay { get; }
        int? ShortPeriodDays { get; }
        string? ValidFromField { get; }
        string? ValidToField { get; }
        string? DurationField { get; }
        string? ValidityRulesJson { get; }
        int? MaxValidDays { get; }
    }

    /// <summary>
    /// A document template designed without code (Admin → Licences → Templates): HTML with Liquid-style placeholders
    /// ({{ data.applicantName }}, {% for row in data.plots %}…{% endfor %}, {% if … %}), its own styles and page. Used by
    /// licences and documents instead of a Razor view. See docs/licensing_module.md (Templates).
    /// </summary>
    public class utblLicTemplate
    {
        public int Id { get; set; }

        /// <summary>What services refer to it by, e.g. "ec-certificate". Unique; it cannot change once saved.</summary>
        public string Code { get; set; } = string.Empty;
        public string Name { get; set; } = string.Empty;

        /// <summary>The page body: HTML with placeholders.</summary>
        public string Body { get; set; } = string.Empty;

        /// <summary>Optional styles for the page (no &lt;style&gt; tag).</summary>
        public string? Css { get; set; }

        /// <summary>A4, A3, A5, Letter or Legal (null: A4) and orientation; they win over the service's page settings.</summary>
        public string? PageSize { get; set; }
        public bool Landscape { get; set; }

        public bool IsActive { get; set; } = true;
        public string CreatedById { get; set; } = string.Empty;
        public DateTime CreatedOn { get; set; } = DateTime.UtcNow;
        public string? LastModifiedById { get; set; }
        public DateTime? LastModifiedOn { get; set; }
    }

    /// <summary>
    /// A document a service issues besides its licence, or without one (Admin → Licences → Documents): an ID card, a
    /// transit permit, an approval sheet. Each has its own moment of issue, number, validity and template, and may be
    /// issued only when an answer holds. Issued once per application (utblLicDocuments).
    /// </summary>
    public class utblLicDocumentType : IValidityRule
    {
        public int Id { get; set; }
        public string ServiceCode { get; set; } = string.Empty;

        /// <summary>Unique within the service, e.g. "id-card"; it cannot change once saved.</summary>
        public string Key { get; set; } = string.Empty;
        public string Name { get; set; } = string.Empty;
        public int SortOrder { get; set; }

        /// <summary>When it is issued; WithLicence: right after the service's licence is recorded.</summary>
        public LicenceIssueOn IssueOn { get; set; } = LicenceIssueOn.WithLicence;

        /// <summary>FeePaid: the payment purpose. Action: the button's key.</summary>
        public string? IssueFeePurpose { get; set; }
        public string? IssueActionKey { get; set; }

        /// <summary>Issued only when this holds (JSON <c>DocumentRule</c>: field + values); null: always.</summary>
        public string? ConditionJson { get; set; }

        public DocumentNumbering Numbering { get; set; } = DocumentNumbering.Own;

        /// <summary>Own numbering: the pattern (like the licence's: {seq}, {year}, {fy}, {service}).</summary>
        public string? NumberPattern { get; set; }

        public LicenceValidityKind ValidityKind { get; set; } = LicenceValidityKind.SameAsLicence;
        public int? DurationValue { get; set; }
        public LicenceDurationUnit? DurationUnit { get; set; }
        public int? FixedEndMonth { get; set; }
        public int? FixedEndDay { get; set; }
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

        /// <summary>A designed template (utblLicTemplates.Code) or a Razor view of the host; neither: the standard layout.</summary>
        public string? TemplateCode { get; set; }
        public string? DocumentView { get; set; }

        /// <summary>Another title or template chosen by an answer (JSON list of <c>DocumentVariant</c>; the first that holds wins).</summary>
        public string? VariantsJson { get; set; }

        public string? PageSize { get; set; }
        public bool Landscape { get; set; }
        public string? DownloadLabel { get; set; }

        /// <summary>The applicant may download it (otherwise officers and administrators only, e.g. an internal approval sheet).</summary>
        public bool ApplicantCanDownload { get; set; } = true;

        public bool IsActive { get; set; } = true;
        public string CreatedById { get; set; } = string.Empty;
        public DateTime CreatedOn { get; set; } = DateTime.UtcNow;
        public string? LastModifiedById { get; set; }
        public DateTime? LastModifiedOn { get; set; }
    }

    /// <summary>A document issued for an application (one per document type and application).</summary>
    public class utblLicDocument
    {
        public Guid Id { get; set; } = Guid.NewGuid();
        public string ServiceCode { get; set; } = string.Empty;
        public string DocumentKey { get; set; } = string.Empty;
        public string SubjectId { get; set; } = string.Empty;
        public string? SubjectNumber { get; set; }
        public string HolderUserId { get; set; } = string.Empty;

        /// <summary>The licence of the same application, when the service has one (its number or validity may be used).</summary>
        public Guid? LicenceId { get; set; }

        /// <summary>Null: the document has no number.</summary>
        public string? Number { get; set; }

        /// <summary>The title it was issued with (the type's name, or a variant's).</summary>
        public string Title { get; set; } = string.Empty;

        /// <summary>The template or view chosen when issued (a variant's, else the type's).</summary>
        public string? TemplateCode { get; set; }
        public string? DocumentView { get; set; }

        public DateTime IssuedOn { get; set; } = DateTime.UtcNow;
        public string? IssuedById { get; set; }
        public DateTime ValidFrom { get; set; }
        public DateTime? ValidTo { get; set; }

        public LicenceStatus Status { get; set; } = LicenceStatus.Active;
        public string? RevokedReason { get; set; }

        /// <summary>What it prints, fixed when issued (the same snapshot as licences).</summary>
        public string? SnapshotJson { get; set; }
        public DateTime CreatedOn { get; set; } = DateTime.UtcNow;
    }
}
