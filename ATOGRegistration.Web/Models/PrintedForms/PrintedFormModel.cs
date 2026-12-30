using ATOGRegistration.Application.DTOs;

namespace ATOGRegistration.Web.Models.PrintedForms
{
    /// <summary>
    /// A saved form laid out for printing (Views/Shared/PrintedForm): an officer report or the applicant's form, built
    /// from the form's own questions and answers by <see cref="Services.PrintedForms.PrintedFormBuilder"/>, shown as a
    /// printable page or downloaded as a PDF (Rotativa). Laid out by the form's settings: the standard layout, a template
    /// designed in Admin (<see cref="TemplateHtml"/>) or a view of the site (Views/PrintedForms/{name}).
    /// </summary>
    public class PrintedFormModel
    {
        public string Title { get; set; } = string.Empty;
        public FormPrintSettingsDto Settings { get; set; } = new();

        /// <summary>Application number, service, applicant… (shown when Settings.ShowApplicationDetails).</summary>
        public List<PrintedDetail> Details { get; set; } = new();

        /// <summary>Who saved the report and when (shown when Settings.ShowSavedBy).</summary>
        public string? SavedBy { get; set; }
        public DateTime? SavedOn { get; set; }

        /// <summary>One section per page of the form.</summary>
        public List<PrintedSection> Pages { get; set; } = new();

        public SiteBrandingDto Branding { get; set; } = new();

        /// <summary>The site logo as a data address (the PDF maker cannot fetch site addresses), or null.</summary>
        public string? LogoDataUri { get; set; }

        /// <summary>Made for the PDF (no toolbar, no page shadow).</summary>
        public bool ForPdf { get; set; }

        /// <summary>The printable page's "Download PDF" link.</summary>
        public string? PdfUrl { get; set; }

        public DateTime PrintedOn { get; set; } = DateTime.Now;

        /// <summary>The form definition (its print template is read by this id).</summary>
        public string? FormId { get; set; }

        /// <summary>The form's schema and answers (a template's answers are read from them).</summary>
        public string SchemaJson { get; set; } = "{}";
        public string? DataJson { get; set; }

        /// <summary>The application printed from (a template names its other forms); null: none.</summary>
        public string? SubjectId { get; set; }

        /// <summary>
        /// The application's forms a template may name (forms.&lt;form&gt;): read when the form prints with a template;
        /// already set (e.g. a preview), they are used as they are.
        /// </summary>
        public List<PrintedOtherForm>? Forms { get; set; }

        /// <summary>Template layout: the filled-in template, made safe (null: the standard layout).</summary>
        public string? TemplateHtml { get; set; }
        public string? TemplateCss { get; set; }
    }

    /// <summary>
    /// One form of the application for a template (forms.&lt;form&gt;): an applicant's form, or the latest saved copy of a
    /// report form; <see cref="Sections"/> hold every question, answered or not.
    /// </summary>
    public class PrintedOtherForm
    {
        public string FormId { get; set; } = string.Empty;

        /// <summary>The form's own name (its key in templates).</summary>
        public string Name { get; set; } = string.Empty;

        /// <summary>As the application or the step shows it.</summary>
        public string Title { get; set; } = string.Empty;

        public bool IsReport { get; set; }

        /// <summary>The applicant's main form (applicationForm).</summary>
        public bool IsMainApplicationForm { get; set; }

        public List<PrintedSection> Sections { get; set; } = new();
        public string SchemaJson { get; set; } = "{}";
        public string? DataJson { get; set; }
        public string? SavedBy { get; set; }
        public DateTime? SavedOn { get; set; }
    }

    /// <param name="Key">The name templates use for it under <c>application</c> (number, service, applicant…).</param>
    public record PrintedDetail(string Label, string Value, string? Key = null);

    public class PrintedSection
    {
        public string? Title { get; set; }
        public List<PrintedItem> Items { get; set; } = new();
    }

    public enum PrintedItemKind
    {
        /// <summary>A question and its answer (text, image, files).</summary>
        Answer,

        /// <summary>A panel: a heading over its questions.</summary>
        Group,

        /// <summary>A grid (matrix): column headings and rows of cells.</summary>
        Table,

        /// <summary>A repeated panel: one block of questions per entry.</summary>
        Repeat,

        /// <summary>Text the form shows (instructions), printed as it is.</summary>
        Note
    }

    public class PrintedItem
    {
        public PrintedItemKind Kind { get; set; }
        public string Label { get; set; } = string.Empty;

        /// <summary>The question's name in the answers (templates use it: <c>answers.&lt;name&gt;</c>); null for notes.</summary>
        public string? Name { get; set; }

        /// <summary>Answer: the answer as text (null: unanswered). Note: the text.</summary>
        public string? Text { get; set; }

        /// <summary>Answer: a drawn signature / image answer (data address).</summary>
        public string? ImageSrc { get; set; }

        /// <summary>Answer: names of uploaded files.</summary>
        public List<string> Files { get; set; } = new();

        /// <summary>Answer: where each file opens on screen (same order as <see cref="Files"/>; null: not linkable).</summary>
        public List<string?> FileUrls { get; set; } = new();

        /// <summary>Group: its questions.</summary>
        public List<PrintedItem> Children { get; set; } = new();

        /// <summary>Table: column headings (the first is the row heading, when rows have names).</summary>
        public List<string> Columns { get; set; } = new();
        public List<List<string>> Rows { get; set; } = new();

        /// <summary>Repeat: the questions of each entry.</summary>
        public List<List<PrintedItem>> Entries { get; set; } = new();

        public bool IsEmpty => Kind switch
        {
            PrintedItemKind.Answer => string.IsNullOrEmpty(Text) && ImageSrc == null && Files.Count == 0,
            PrintedItemKind.Group => Children.All(c => c.IsEmpty),
            PrintedItemKind.Table => Rows.Count == 0,
            PrintedItemKind.Repeat => Entries.Count == 0,
            _ => false
        };
    }
}
