namespace ATOGRegistration.Application.DTOs
{
    /// <summary>
    /// A licence / certificate document for any service (api/licences/{id}/document): the licence, its service's
    /// document settings (its own Razor partial view, page size, orientation) and the details fixed when it was recorded
    /// (<see cref="SnapshotJson"/>: applicationNumber, applicationType, applicantName, submittedOn, data, approvals,
    /// fees). The Web app renders it with Rotativa.
    /// </summary>
    public class LicenceDocumentDto
    {
        /// <summary>The licence (an issued document: its licence, or empty when the service has none).</summary>
        public Guid LicenceId { get; set; }

        /// <summary>Set for an issued document (Admin → Licences → Documents); null for the licence itself.</summary>
        public Guid? DocumentId { get; set; }
        public string Name { get; set; } = string.Empty;
        public string ServiceCode { get; set; } = string.Empty;
        public string LicenceNumber { get; set; } = string.Empty;
        public string SubjectId { get; set; } = string.Empty;
        public string? SubjectNumber { get; set; }
        public string HolderUserId { get; set; } = string.Empty;
        public DateTime IssuedOn { get; set; }
        public DateTime ValidFrom { get; set; }
        public DateTime? ValidTo { get; set; }
        public string Status { get; set; } = string.Empty;

        /// <summary>Active and not expired.</summary>
        public bool IsValid { get; set; }

        /// <summary>The service's partial view (null: the standard certificate), page size (A4…) and orientation.</summary>
        public string? DocumentView { get; set; }
        public string PageSize { get; set; } = "A4";
        public bool Landscape { get; set; }
        public string DocumentLabel { get; set; } = "Download";

        public string SnapshotJson { get; set; } = "{}";

        /// <summary>
        /// A designed template, rendered (values encoded; images as data). The Web app sanitises it, puts in the QR code
        /// (__DOC_QR__) and the verification address (__DOC_VERIFY_URL__), and prints it instead of a view.
        /// </summary>
        public string? RenderedHtml { get; set; }
        public string? RenderedCss { get; set; }
    }

    /// <summary>The template editor's preview: the unsaved body with an application's details (by its number).</summary>
    public class TemplatePreviewRequestDto
    {
        [System.ComponentModel.DataAnnotations.Required, System.ComponentModel.DataAnnotations.StringLength(500_000)]
        public string Body { get; set; } = string.Empty;

        [System.ComponentModel.DataAnnotations.StringLength(100_000)]
        public string? Css { get; set; }

        [System.ComponentModel.DataAnnotations.StringLength(100)]
        public string? ApplicationNumber { get; set; }

        [System.ComponentModel.DataAnnotations.StringLength(200)]
        public string? Title { get; set; }
    }

    /// <summary>A document issued for an application, on its row of the list (download button).</summary>
    public class ApplicationDocumentInfoDto
    {
        public Guid DocumentId { get; set; }
        public string Title { get; set; } = string.Empty;
        public string? Number { get; set; }
        public string DownloadLabel { get; set; } = string.Empty;
        public bool IsValid { get; set; }
    }
}
