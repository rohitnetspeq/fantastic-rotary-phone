namespace ATOGRegistration.Workflow.Models.Entities
{
    /// <summary>
    /// An officer's check of one uploaded document at a step (ReviewParams.DocumentChecks). The latest row per step and
    /// document counts, and only while the file is the one checked (Fingerprint). Rows are kept as the history.
    /// </summary>
    public class utblWfDocumentCheck
    {
        public long Id { get; set; }
        public Guid InstanceId { get; set; }
        public string NodeId { get; set; } = string.Empty;
        public Guid TaskId { get; set; }

        /// <summary>The upload question (e.g. ageProof, doc_landRecord).</summary>
        public string FieldName { get; set; } = string.Empty;

        /// <summary>A hash of the answer as checked: another upload changes it.</summary>
        public string Fingerprint { get; set; } = string.Empty;

        /// <summary>The status key; null: the officer took the check back.</summary>
        public string? Status { get; set; }
        public bool IsOk { get; set; }
        public string? Remarks { get; set; }

        public string CheckedById { get; set; } = string.Empty;
        public string? CheckedByName { get; set; }
        public DateTime CheckedOn { get; set; } = DateTime.UtcNow;

        /// <summary>Cleared by a resubmission or a change of jurisdiction (the step's settings say which).</summary>
        public DateTime? ClearedOn { get; set; }
    }
}
