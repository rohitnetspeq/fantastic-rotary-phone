namespace ATOGRegistration.Csc.Models
{
    /// <summary>An application, as the host gives it.</summary>
    public class CscSubject
    {
        public string SubjectId { get; set; } = string.Empty;
        public string? SubjectNumber { get; set; }
        public string? ServiceCode { get; set; }

        /// <summary>It was submitted before (a later VLE pays the "new VLE" fee, not the first-submission fee).</summary>
        public bool SubmittedBefore { get; set; }
    }

    /// <summary>The signed-in VLE.</summary>
    public class CscVle
    {
        public string UserId { get; set; } = string.Empty;
        public string? CscId { get; set; }
        public string? Name { get; set; }

        public bool IsVle => !string.IsNullOrWhiteSpace(CscId);
    }

    public class CscFeeDto
    {
        /// <summary>The VLE must pay before submitting.</summary>
        public bool Required { get; set; }

        public decimal Amount { get; set; }
        public CscFeeKind? Kind { get; set; }

        /// <summary>"VLE service fee (first submission)" / "VLE service fee (new VLE)".</summary>
        public string? Label { get; set; }

        /// <summary>The VLE's successful payment for this application, if any.</summary>
        public CscPaymentDto? Paid { get; set; }

        /// <summary>The VLE's latest attempt still awaiting CSC's answer, if any.</summary>
        public CscPaymentDto? Pending { get; set; }
    }

    /// <summary>The form the browser posts to CSC's wallet page.</summary>
    public class CscCheckoutDto
    {
        public Guid PaymentId { get; set; }
        public string MerchantTxn { get; set; } = string.Empty;
        public decimal Amount { get; set; }
        public string Url { get; set; } = string.Empty;
        public Dictionary<string, string> Fields { get; set; } = new();
    }

    public class CscPaymentDto
    {
        public Guid Id { get; set; }
        public string MerchantTxn { get; set; } = string.Empty;
        public string SubjectId { get; set; } = string.Empty;
        public string? SubjectNumber { get; set; }
        public string? ServiceCode { get; set; }
        public string VleUserId { get; set; } = string.Empty;
        public string CscId { get; set; } = string.Empty;
        public string? VleName { get; set; }
        public CscFeeKind Kind { get; set; }
        public decimal Amount { get; set; }
        public CscPaymentStatus Status { get; set; }
        public string? CscTxn { get; set; }
        public string? StatusMessage { get; set; }
        public string? ContinueUrl { get; set; }
        public DateTime CreatedOn { get; set; }
        public DateTime? PaidOn { get; set; }
        public DateTime? LastCheckedOn { get; set; }
    }

    public class CscPaymentLogDto
    {
        public long Id { get; set; }
        public Guid? PaymentId { get; set; }
        public string? MerchantTxn { get; set; }
        public CscLogSource Source { get; set; }
        public bool Verified { get; set; }
        public string? TxnStatus { get; set; }
        public string? StatusMessage { get; set; }
        public string? CscTxn { get; set; }
        public string? CscId { get; set; }
        public string? TxnAmount { get; set; }
        public string? FieldsJson { get; set; }
        public string? Problem { get; set; }
        public DateTime CreatedOn { get; set; }
    }

    public class CscPaymentFilter
    {
        public string? SubjectId { get; set; }
        public string? VleUserId { get; set; }
        public string? CscId { get; set; }
        public string? ServiceCode { get; set; }

        /// <summary>Application number, merchant or CSC transaction id (contains).</summary>
        public string? Search { get; set; }

        public CscPaymentStatus? Status { get; set; }
        public DateTime? From { get; set; }
        public DateTime? To { get; set; }
        public int Page { get; set; } = 1;
        public int PageSize { get; set; } = 50;
    }

    public class CscPagedResult<T>
    {
        public List<T> Items { get; set; } = new();
        public int TotalCount { get; set; }
        public int Page { get; set; }
        public int PageSize { get; set; }
    }
}
