using System.ComponentModel.DataAnnotations;

namespace ATOGRegistration.Application.DTOs
{
    public class ReportFormDto
    {
        public string Id { get; set; } = string.Empty;
        public string Name { get; set; } = string.Empty;
        public int Version { get; set; }

        /// <summary>Draft, Published, …</summary>
        public string Status { get; set; } = string.Empty;

        /// <summary>True: a report officers fill at a workflow step; false: an application form.</summary>
        public bool IsOfficerReport { get; set; }

        /// <summary>Roles that fill it (empty = any officer of the step using it).</summary>
        public List<string> Roles { get; set; } = new();

        /// <summary>For reports: the applicant sees the saved reports on their application.</summary>
        public bool ApplicantCanView { get; set; }

        /// <summary>Application types that use it as their application form (it cannot become a report while used).</summary>
        public List<string> UsedByApplicationTypes { get; set; } = new();

        /// <summary>How its printable page / PDF looks.</summary>
        public FormPrintSettingsDto Print { get; set; } = new();
    }

    public class SaveReportFormDto
    {
        [Required, StringLength(450)]
        public string FormId { get; set; } = string.Empty;

        public bool IsOfficerReport { get; set; }

        public List<string> Roles { get; set; } = new();

        public bool ApplicantCanView { get; set; }

        /// <summary>How its printable page / PDF looks (null: left as it is).</summary>
        public FormPrintSettingsDto? Print { get; set; }
    }

    /// <summary>
    /// How a saved form (an officer report or the applicant's form) prints: "Download PDF" / "Print" of a saved report
    /// and of the application. Laid out from the form's own questions and answers; set per form in Admin → Workflows →
    /// Report forms. E.g. an inspection report printed with signature boxes, signed by hand and uploaded at a later button.
    /// </summary>
    public class FormPrintSettingsDto
    {
        /// <summary>Offer "Download PDF" / "Print" for it.</summary>
        public bool Enabled { get; set; } = true;

        /// <summary>Heading printed (empty: the report's or form's name).</summary>
        [StringLength(200)]
        public string? Title { get; set; }

        /// <summary>A4 | A3 | A5 | Legal | Letter.</summary>
        [StringLength(10)]
        public string PageSize { get; set; } = "A4";

        public bool Landscape { get; set; }

        /// <summary>Application number, service, applicant and date above the answers.</summary>
        public bool ShowApplicationDetails { get; set; } = true;

        /// <summary>Who saved it and when (reports).</summary>
        public bool ShowSavedBy { get; set; } = true;

        /// <summary>Page names of a multi-page form as section headings.</summary>
        public bool ShowPageTitles { get; set; } = true;

        /// <summary>Questions left empty are printed too (with a blank line, e.g. to fill by hand); otherwise left out.</summary>
        public bool ShowUnanswered { get; set; }

        /// <summary>Text above the answers (e.g. a reference or an instruction).</summary>
        [StringLength(2000)]
        public string? IntroText { get; set; }

        /// <summary>Signature boxes at the end, one per caption (e.g. "Signature of the inspecting officer", "Date and seal").</summary>
        public List<string> SignatureLines { get; set; } = new();

        /// <summary>Printed at the foot of every page (e.g. "Sign and upload this report").</summary>
        [StringLength(500)]
        public string? FooterText { get; set; }

        /// <summary>
        /// How the body is laid out (<see cref="PrintLayouts"/>): the standard layout from the questions and answers above,
        /// a template designed in Admin (<see cref="TemplateHtml"/>), or a view of the site (<see cref="ViewName"/>).
        /// </summary>
        [StringLength(20)]
        public string Layout { get; set; } = PrintLayouts.Standard;

        /// <summary>Template layout: HTML with the Liquid-style names and filters of the licence templates.</summary>
        [StringLength(200000)]
        public string? TemplateHtml { get; set; }

        /// <summary>Template layout: its styles.</summary>
        [StringLength(50000)]
        public string? TemplateCss { get; set; }

        /// <summary>View layout: Views/PrintedForms/{ViewName}.cshtml of the site, given the printed form's model.</summary>
        [StringLength(100), RegularExpression(@"^[A-Za-z0-9_\-]+$", ErrorMessage = "A view name has letters, digits, - and _ only.")]
        public string? ViewName { get; set; }

        /// <summary>
        /// The officers' own version (settings and layout), e.g. an office copy with internal remarks; null: officers get
        /// the same as the applicant. Only on the stored settings, never inside the officers' version itself.
        /// </summary>
        public FormPrintSettingsDto? Officer { get; set; }

        /// <summary>
        /// Who these settings were picked for (<see cref="PrintAudiences"/>), set when handed to a viewer by
        /// <see cref="ForViewer"/>; not stored.
        /// </summary>
        [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
        public string? Audience { get; set; }

        public static readonly string[] PageSizes = { "A4", "A3", "A5", "Legal", "Letter" };

        /// <summary>The version a viewer gets: the officers' one when set and the viewer is not the applicant, else these.</summary>
        public FormPrintSettingsDto ForViewer(bool isApplicant)
        {
            var chosen = !isApplicant && Officer != null ? Officer : this;
            var copy = (FormPrintSettingsDto)chosen.MemberwiseClone();
            copy.SignatureLines = chosen.SignatureLines.ToList();
            copy.Officer = null;
            copy.Audience = isApplicant ? PrintAudiences.Applicant : PrintAudiences.Officer;
            return copy;
        }

        private static readonly System.Text.Json.JsonSerializerOptions Json = new(System.Text.Json.JsonSerializerDefaults.Web);

        /// <summary>The stored settings, or the defaults when there are none or they cannot be read.</summary>
        public static FormPrintSettingsDto Parse(string? json)
        {
            if (string.IsNullOrWhiteSpace(json))
                return new FormPrintSettingsDto();
            try
            {
                return System.Text.Json.JsonSerializer.Deserialize<FormPrintSettingsDto>(json, Json) ?? new FormPrintSettingsDto();
            }
            catch (System.Text.Json.JsonException)
            {
                return new FormPrintSettingsDto();
            }
        }

        /// <summary>For storing: trimmed, empty signature captions dropped (at most 6), an unknown page size made A4.</summary>
        public string Serialize()
        {
            Normalize();
            if (Officer != null)
            {
                Officer.Officer = null;
                Officer.Normalize();
            }
            return System.Text.Json.JsonSerializer.Serialize(this, Json);
        }

        /// <summary>What is wrong with the layouts (a template that does not parse is checked by the caller), or null.</summary>
        public string? LayoutProblem()
        {
            foreach (var (version, name) in new[] { (this, "The print layout"), (Officer, "The officers' print layout") })
            {
                if (version == null)
                    continue;
                if (version.Layout == PrintLayouts.Template && string.IsNullOrWhiteSpace(version.TemplateHtml))
                    return name + " is a template, but the template is empty.";
                if (version.Layout == PrintLayouts.View && string.IsNullOrWhiteSpace(version.ViewName))
                    return name + " is a view, but no view name is given.";
            }
            return null;
        }

        private void Normalize()
        {
            Audience = null;
            if (!PrintLayouts.All.Contains(Layout))
                Layout = PrintLayouts.Standard;
            TemplateHtml = string.IsNullOrWhiteSpace(TemplateHtml) ? null : TemplateHtml;
            TemplateCss = string.IsNullOrWhiteSpace(TemplateCss) ? null : TemplateCss;
            ViewName = string.IsNullOrWhiteSpace(ViewName) ? null : ViewName.Trim();
            SignatureLines = SignatureLines.Select(s => s?.Trim() ?? string.Empty).Where(s => s.Length > 0).Take(6).ToList();
            Title = string.IsNullOrWhiteSpace(Title) ? null : Title.Trim();
            IntroText = string.IsNullOrWhiteSpace(IntroText) ? null : IntroText.Trim();
            FooterText = string.IsNullOrWhiteSpace(FooterText) ? null : FooterText.Trim();
            if (!PageSizes.Contains(PageSize))
                PageSize = "A4";
        }
    }

    /// <summary>How a printed form's body is laid out (<see cref="FormPrintSettingsDto.Layout"/>).</summary>
    public static class PrintLayouts
    {
        /// <summary>From the form's questions and answers, shaped by the settings (Views/Shared/PrintedForm).</summary>
        public const string Standard = "standard";

        /// <summary>A template designed in Admin → Workflows → Report forms → Print / PDF.</summary>
        public const string Template = "template";

        /// <summary>A view of the site, Views/PrintedForms/{name}.cshtml, for layouts a template cannot do.</summary>
        public const string View = "view";

        public static readonly string[] All = { Standard, Template, View };
    }

    /// <summary>Who a printed form is for (<see cref="FormPrintSettingsDto.Audience"/>).</summary>
    public static class PrintAudiences
    {
        /// <summary>The applicant (or whoever filed the application for them).</summary>
        public const string Applicant = "applicant";

        public const string Officer = "officer";
    }

    /// <summary>A printed form's template filled in (the template is read from the form's settings, not sent).</summary>
    public class RenderPrintTemplateDto
    {
        [Required, StringLength(450)]
        public string FormId { get; set; } = string.Empty;

        /// <summary><see cref="PrintAudiences"/>: whose version's template.</summary>
        [StringLength(20)]
        public string? Audience { get; set; }

        /// <summary>The names the template uses (title, site, application, answers, pages…).</summary>
        [Required]
        public System.Text.Json.Nodes.JsonObject Model { get; set; } = new();
    }

    /// <summary>
    /// The print dialog's preview: the template as typed (not saved yet) filled in with the names of a sample
    /// application. Admin only (Workflow.Manage), since the template comes from the caller.
    /// </summary>
    public class PreviewPrintTemplateDto
    {
        [Required]
        public string TemplateHtml { get; set; } = string.Empty;

        public string? TemplateCss { get; set; }

        [Required]
        public System.Text.Json.Nodes.JsonObject Model { get; set; } = new();
    }

    public class RenderedPrintTemplateDto
    {
        public string Html { get; set; } = string.Empty;
        public string? Css { get; set; }
    }
}
