namespace ATOGRegistration.Web.Models.Instructions
{
    /// <summary>
    /// A "Before you apply" page: a service's own view Views/Instructions/{Name}.cshtml (static content, nothing saved)
    /// inside Views/Instructions/Page.cshtml, which adds Agree and proceed. A form opens it first when
    /// "Instructions:Forms" in appsettings maps the form's id to the view's name; the same view can be included in any
    /// other page with &lt;partial name="~/Views/Instructions/{Name}.cshtml" /&gt;.
    /// </summary>
    public class InstructionsPageModel
    {
        public string Name { get; set; } = string.Empty;
        public string ContentView { get; set; } = string.Empty;

        /// <summary>The form of a new application (Proceed opens it).</summary>
        public string? FormId { get; set; }

        /// <summary>Where Proceed goes (empty: an information page only, no Proceed button).</summary>
        public string ProceedUrl { get; set; } = string.Empty;
    }

    /// <summary>The kinds of application a form can map its own instructions to ("Instructions:Forms").</summary>
    public static class InstructionKinds
    {
        public const string New = "New";
        public const string Renewal = "Renewal";
        public const string Change = "Change";
        public const string Extension = "Extension";
    }

    /// <summary>A file the applicant downloads (a prescribed format, guidelines, a notification).</summary>
    public class InstructionDownload
    {
        public InstructionDownload() { }

        public InstructionDownload(string title, string path, string? note = null)
        {
            Title = title;
            Path = path;
            Note = note;
        }

        public string Title { get; set; } = string.Empty;

        /// <summary>Under wwwroot ("~/downloads/etrade/form-vi.pdf") or a full address.</summary>
        public string Path { get; set; } = string.Empty;
        public string? Note { get; set; }
    }

    /// <summary>The undertaking the applicant must tick before Proceed opens the form (not saved).</summary>
    public class InstructionDeclaration
    {
        public string Title { get; set; } = "Declaration";
        public string? Intro { get; set; } = "I hereby declare that:";
        public List<string> Points { get; set; } = new();
        public string AgreeText { get; set; } = "I have read and agree to the above";
    }
}
