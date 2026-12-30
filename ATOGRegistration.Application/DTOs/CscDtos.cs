using System.ComponentModel.DataAnnotations;

namespace ATOGRegistration.Application.DTOs
{
    /// <summary>The "Pay from CSC wallet" form (Csc/Pay → Csc/Start).</summary>
    public class CscPayFormDto
    {
        [Required, StringLength(100)]
        public string ApplicationId { get; set; } = string.Empty;

        [StringLength(500)]
        public string? ReturnTo { get; set; }
    }

    /// <summary>"Check again" on a wallet payment awaiting CSC's answer.</summary>
    public class CscRefreshFormDto
    {
        [Required]
        public Guid Id { get; set; }
    }

    /// <summary>POST api/csc/start.</summary>
    public class CscStartDto
    {
        public string SubjectId { get; set; } = string.Empty;
        public string? ContinueUrl { get; set; }
        public string? ReturnUrl { get; set; }
    }

    /// <summary>The form posted to CSC's wallet page (api/csc/start).</summary>
    public class CscCheckoutViewDto
    {
        public Guid PaymentId { get; set; }
        public string MerchantTxn { get; set; } = string.Empty;
        public decimal Amount { get; set; }
        public string Url { get; set; } = string.Empty;
        public Dictionary<string, string> Fields { get; set; } = new();
    }

    /// <summary>POST api/csc/callback: the wallet's bridgeResponseMessage, relayed.</summary>
    public class CscCallbackDto
    {
        public string? Message { get; set; }
    }

    public class CscCallbackResultDto
    {
        public Guid PaymentId { get; set; }
        public int Status { get; set; }
        public decimal Amount { get; set; }
        public string? SubjectNumber { get; set; }
        public string? StatusMessage { get; set; }
        public string? ContinueUrl { get; set; }
    }

    /// <summary>A VLE service fee payment (api/csc/payments).</summary>
    public class CscPaymentViewDto
    {
        public Guid Id { get; set; }
        public string MerchantTxn { get; set; } = string.Empty;
        public string SubjectId { get; set; } = string.Empty;
        public string? SubjectNumber { get; set; }
        public string? ServiceCode { get; set; }
        public string VleUserId { get; set; } = string.Empty;
        public string CscId { get; set; } = string.Empty;
        public string? VleName { get; set; }

        /// <summary>1 first submission, 2 new VLE.</summary>
        public int Kind { get; set; }
        public decimal Amount { get; set; }

        /// <summary>1 pending, 2 paid, 3 failed.</summary>
        public int Status { get; set; }
        public string? CscTxn { get; set; }
        public string? StatusMessage { get; set; }
        public string? ContinueUrl { get; set; }
        public DateTime CreatedOn { get; set; }
        public DateTime? PaidOn { get; set; }
        public DateTime? LastCheckedOn { get; set; }

        public string KindName => Kind == 1 ? "First submission" : "New VLE";
        public string StatusName => Status switch { 2 => "Paid", 3 => "Failed", _ => "Pending" };
    }

    public class CscPaymentLogViewDto
    {
        public long Id { get; set; }
        public string? MerchantTxn { get; set; }

        /// <summary>1 wallet callback, 2 Bridge enquiry.</summary>
        public int Source { get; set; }
        public bool Verified { get; set; }
        public string? TxnStatus { get; set; }
        public string? StatusMessage { get; set; }
        public string? CscTxn { get; set; }
        public string? CscId { get; set; }
        public string? TxnAmount { get; set; }
        public string? FieldsJson { get; set; }
        public string? Problem { get; set; }
        public DateTime CreatedOn { get; set; }

        public string SourceName => Source == 2 ? "Bridge enquiry" : "Wallet callback";
    }

    public class CscPaymentPageDto
    {
        public List<CscPaymentViewDto> Items { get; set; } = new();
        public int TotalCount { get; set; }
        public int Page { get; set; }
        public int PageSize { get; set; }
    }
}
