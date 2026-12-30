namespace ATOGRegistration.Payment.Models.Dtos
{
    /// <summary>One charge of an assessed fee.</summary>
    public class FeeAssessmentItemDto
    {
        /// <summary>
        /// Stable id of the item across assessments: "rule:&lt;fee line id&gt;" for a charge worked out from a fee line,
        /// otherwise the id given when it was added (any text up to 50 characters; empty on a new item: one is made).
        /// </summary>
        public string? Key { get; set; }

        /// <summary>The fee line it was worked out from, if any.</summary>
        public int? RuleId { get; set; }

        public string Label { get; set; } = string.Empty;

        /// <summary>The amount charged, or with <see cref="Exempt"/> what it would have been.</summary>
        public decimal Amount { get; set; }

        /// <summary>Charged as nothing, with <see cref="ExemptReason"/> (order reference or reason).</summary>
        public bool Exempt { get; set; }
        public string? ExemptReason { get; set; }

        /// <summary>A note shown with the charge, e.g. "1,200 sq ft × ₹2.50" or "3 years".</summary>
        public string? Note { get; set; }
    }

    /// <summary>
    /// What the one assessing may change (null on a request: everything, e.g. a service's own code). The host decides
    /// it, e.g. from the workflow step's settings.
    /// </summary>
    public class FeeAssessmentPermissions
    {
        public bool CanChangeAmounts { get; set; }
        public bool CanAddItems { get; set; }
        public bool CanRemoveItems { get; set; }
        public bool CanExempt { get; set; }
        public bool CanRecalculate { get; set; }
    }

    /// <summary>Assesses a record's fee: its items replace the fee as it was (worked out from the fee lines or assessed).</summary>
    public class SaveFeeAssessmentRequest
    {
        public string SubjectId { get; set; } = string.Empty;
        public string Purpose { get; set; } = "payment";
        public string? ServiceCode { get; set; }
        public List<FeeAssessmentItemDto> Items { get; set; } = new();

        /// <summary>Instead of items: the fee is worked out from the fee lines again.</summary>
        public bool Recalculate { get; set; }
        public string? Remarks { get; set; }

        /// <summary>Where it is assessed (shown in the history), e.g. the workflow step's name.</summary>
        public string? StepName { get; set; }

        /// <summary>officer | integration | admin</summary>
        public string Source { get; set; } = "officer";

        /// <summary>What may change compared with the fee as it is now; null: anything.</summary>
        public FeeAssessmentPermissions? Allowed { get; set; }
    }

    /// <summary>A record's fee for assessing: as it is now (items), and its assessments.</summary>
    public class FeeAssessmentDto
    {
        public string SubjectId { get; set; } = string.Empty;
        public string Purpose { get; set; } = "payment";

        /// <summary>The fee as it is now: assessed, or worked out from the fee lines (each line an item).</summary>
        public List<FeeAssessmentItemDto> Items { get; set; } = new();
        public decimal Total { get; set; }

        /// <summary>The fee is assessed (otherwise worked out from the fee lines).</summary>
        public bool IsAssessed { get; set; }

        /// <summary>The fee lines could not be worked out (e.g. an answer they need is missing); the items are then empty.</summary>
        public string? CalculationError { get; set; }

        /// <summary>Why it cannot be assessed now (paid, or a bank receipt awaiting verification); null: it can.</summary>
        public string? LockedReason { get; set; }

        /// <summary>Newest first.</summary>
        public List<FeeAssessmentHistoryDto> History { get; set; } = new();
    }

    public class FeeAssessmentHistoryDto
    {
        public long Id { get; set; }
        public decimal Total { get; set; }

        /// <summary>The fee went back to its fee lines.</summary>
        public bool Recalculated { get; set; }
        public int ItemCount { get; set; }
        public string? Remarks { get; set; }
        public string? StepName { get; set; }
        public string Source { get; set; } = "officer";
        public string AssessedById { get; set; } = string.Empty;
        public string? AssessedByName { get; set; }
        public DateTime AssessedOn { get; set; }
    }
}
