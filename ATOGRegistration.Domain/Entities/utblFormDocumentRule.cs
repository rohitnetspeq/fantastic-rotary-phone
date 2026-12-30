namespace ATOGRegistration.Domain.Entities
{
    /// <summary>
    /// A document an application type asks for (Admin → Configuration → Documents). The form's "Document checklist"
    /// panel gets one upload per document, shown and required as the rules say (evaluated in the form):
    /// <list type="bullet">
    /// <item>a document (<see cref="DocumentCode"/>), always or when <see cref="Condition"/> holds (a form expression,
    /// e.g. <c>{applicantType} = 'COMP'</c>, <c>{isRenewal} = true</c>);</item>
    /// <item>or the documents the chosen items of a master list name (<see cref="ItemsQuestion"/>, <see cref="ItemsList"/>,
    /// <see cref="ItemsAttribute"/>): each item's extra field lists them, e.g. "documents": [{"code","name","required"}].</item>
    /// </list>
    /// The same document from several rules is asked once; it is required when a mandatory rule applies.
    /// </summary>
    public class utblFormDocumentRule
    {
        public int Id { get; set; }

        /// <summary>The application type (workflow service code).</summary>
        public string ServiceCode { get; set; } = string.Empty;

        /// <summary>A document: its key (the upload question is doc_&lt;code&gt;), name and help. Null for an items rule.</summary>
        public string? DocumentCode { get; set; }
        public string? DocumentName { get; set; }
        public string? Description { get; set; }

        /// <summary>
        /// Optional prescribed format the applicant downloads, fills and uploads (e.g. Form VI): a stored file's path
        /// (uploaded on the Documents screen) or an https link, with the link's text. An items rule's documents may
        /// name their own ("template", "templateName" in the item's documents).
        /// </summary>
        public string? TemplatePath { get; set; }
        public string? TemplateName { get; set; }

        /// <summary>Mandatory (an items rule: each item's document says it itself; this is the default).</summary>
        public bool Required { get; set; } = true;

        /// <summary>Optional form expression: the rule applies only when it holds.</summary>
        public string? Condition { get; set; }

        /// <summary>Items rule: the question (choices from the master list) whose chosen items name documents.</summary>
        public string? ItemsQuestion { get; set; }

        /// <summary>Items rule: the master list's code, and the items' extra field listing documents (default "documents").</summary>
        public string? ItemsList { get; set; }
        public string? ItemsAttribute { get; set; }

        public int SortOrder { get; set; }
        public bool IsActive { get; set; } = true;
        public string LastUpdatedBy { get; set; } = string.Empty;
        public DateTime TransDate { get; set; } = DateTime.Now;
    }
}
