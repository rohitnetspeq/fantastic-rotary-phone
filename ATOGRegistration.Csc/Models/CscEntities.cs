namespace ATOGRegistration.Csc.Models
{
    /// <summary>One attempt by a VLE to pay the VLE service fee of an application from their CSC wallet.</summary>
    public class utblCscPayment
    {
        public Guid Id { get; set; } = Guid.NewGuid();

        /// <summary>Our transaction / receipt number sent to CSC (merchant_txn, merchant_receipt_no); unique.</summary>
        public string MerchantTxn { get; set; } = string.Empty;

        /// <summary>The application (host's subject id) and its number and service code.</summary>
        public string SubjectId { get; set; } = string.Empty;
        public string? SubjectNumber { get; set; }
        public string? ServiceCode { get; set; }

        /// <summary>The VLE: Sikkim GO user id and CSC id (whose wallet is debited).</summary>
        public string VleUserId { get; set; } = string.Empty;
        public string CscId { get; set; } = string.Empty;
        public string? VleName { get; set; }

        public CscFeeKind Kind { get; set; }
        public decimal Amount { get; set; }

        public CscPaymentStatus Status { get; set; } = CscPaymentStatus.Pending;

        /// <summary>CSC's transaction id (csc_txn) and its status text.</summary>
        public string? CscTxn { get; set; }
        public string? StatusMessage { get; set; }

        /// <summary>The page the VLE returns to after paying.</summary>
        public string? ContinueUrl { get; set; }

        public DateTime CreatedOn { get; set; } = DateTime.UtcNow;
        public DateTime? PaidOn { get; set; }
        public DateTime? LastCheckedOn { get; set; }
        public int CheckCount { get; set; }
    }

    public enum CscPaymentStatus : byte
    {
        Pending = 1,
        Paid = 2,
        Failed = 3
    }

    /// <summary>Every answer read from CSC (wallet callbacks, Bridge enquiries), decrypted, success or not.</summary>
    public class utblCscPaymentLog
    {
        public long Id { get; set; }
        public Guid? PaymentId { get; set; }
        public string? MerchantTxn { get; set; }
        public CscLogSource Source { get; set; }

        /// <summary>CSC's signature checked out (an unverified message is logged but never applied).</summary>
        public bool Verified { get; set; }

        public string? TxnStatus { get; set; }
        public string? StatusMessage { get; set; }
        public string? CscTxn { get; set; }
        public string? CscId { get; set; }
        public string? TxnAmount { get; set; }

        /// <summary>All fields of the decrypted message (or the problem when it could not be read).</summary>
        public string? FieldsJson { get; set; }

        /// <summary>Why it was not applied, if it was not.</summary>
        public string? Problem { get; set; }

        public DateTime CreatedOn { get; set; } = DateTime.UtcNow;
    }

    public enum CscLogSource : byte
    {
        Callback = 1,
        Enquiry = 2
    }
}
