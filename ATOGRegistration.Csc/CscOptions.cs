namespace ATOGRegistration.Csc
{
    /// <summary>
    /// VLE (CSC operator) settings, section "Csc". A VLE is anyone signed in with a CSC id (Sikkim GO's csc_id claim).
    /// Before a VLE submits an application they pay the VLE service fee from their CSC wallet, once per application and
    /// VLE: <see cref="CscFeeOptions.FirstSubmission"/> when the application is submitted for the first time, else
    /// <see cref="CscFeeOptions.NewVle"/> (a VLE who had not submitted it before, e.g. after it was returned). The same
    /// VLE submitting it again pays nothing.
    /// </summary>
    public class CscOptions
    {
        public const string Section = "Csc";

        /// <summary>Off: VLEs submit like citizens, without the fee.</summary>
        public bool Enabled { get; set; }

        /// <summary>CSC merchant id and product (CSC_MERCHANT_ID, CSC_product_id, CSC_product_name).</summary>
        public string MerchantId { get; set; } = string.Empty;
        public string ProductId { get; set; } = string.Empty;
        public string ProductName { get; set; } = string.Empty;

        /// <summary>CSC's public key and the merchant's private key: PEM, or base64 of the PEM as CSC hands them out.</summary>
        public string CscPublicKey { get; set; } = string.Empty;
        public string MerchantPrivateKey { get; set; } = string.Empty;

        /// <summary>The wallet's payment page: UAT https://payuat.csccloud.in/v1/payment/, live https://wallet.csccloud.in/v1/payment/.</summary>
        public string PayUrl { get; set; } = "https://payuat.csccloud.in/v1/payment/";

        /// <summary>CSC Bridge API (transaction enquiry): UAT https://bridgeuat.csccloud.in/cscbridge/v2/, live https://bridge.csccloud.in/v2/.</summary>
        public string BridgeApiUrl { get; set; } = "https://bridgeuat.csccloud.in/cscbridge/v2/";

        /// <summary>
        /// Where the wallet posts its answer (this site's /Csc/Callback), e.g. https://services.sikkim.gov.in/Csc/Callback.
        /// Empty: the address the VLE used.
        /// </summary>
        public string? ReturnUrl { get; set; }

        /// <summary>csc_share_amount sent with each payment.</summary>
        public string ShareAmount { get; set; } = "0";

        public int TimeoutSeconds { get; set; } = 30;

        public CscFeeOptions Fees { get; set; } = new();

        public CscWorkerOptions Worker { get; set; } = new();

        public bool IsConfigured =>
            !string.IsNullOrWhiteSpace(MerchantId) && !string.IsNullOrWhiteSpace(ProductId)
            && !string.IsNullOrWhiteSpace(CscPublicKey) && !string.IsNullOrWhiteSpace(MerchantPrivateKey)
            && !string.IsNullOrWhiteSpace(PayUrl);
    }

    /// <summary>
    /// The background check of wallet payments CSC has not answered (the VLE closed the window, the callback was lost):
    /// CSC Bridge's transaction enquiry, like LSRS's pending-transaction job.
    /// </summary>
    public class CscWorkerOptions
    {
        public bool Enabled { get; set; } = true;
        public int IntervalMinutes { get; set; } = 10;

        /// <summary>A payment is asked about once it is this old (the VLE may still be paying) …</summary>
        public int MinAgeMinutes { get; set; } = 5;

        /// <summary>… until it is this old, at most <see cref="MaxChecks"/> times; then it stays pending for an officer.</summary>
        public int MaxAgeHours { get; set; } = 48;
        public int MaxChecks { get; set; } = 10;
    }

    public class CscFeeOptions
    {
        /// <summary>The application's first submission by a VLE.</summary>
        public decimal FirstSubmission { get; set; } = 50;

        /// <summary>A later submission by a VLE who had not submitted the application before.</summary>
        public decimal NewVle { get; set; } = 20;

        /// <summary>Per service code (application type), replacing the amounts above where set, e.g. { "TRADE": { "NewVle": 30 } }.</summary>
        public Dictionary<string, CscServiceFee> Services { get; set; } = new(StringComparer.OrdinalIgnoreCase);

        public decimal For(string? serviceCode, CscFeeKind kind)
        {
            var service = !string.IsNullOrWhiteSpace(serviceCode) && Services.TryGetValue(serviceCode.Trim(), out var s) ? s : null;
            return kind == CscFeeKind.FirstSubmission
                ? service?.FirstSubmission ?? FirstSubmission
                : service?.NewVle ?? NewVle;
        }
    }

    public class CscServiceFee
    {
        public decimal? FirstSubmission { get; set; }
        public decimal? NewVle { get; set; }
    }

    public enum CscFeeKind : byte
    {
        FirstSubmission = 1,
        NewVle = 2
    }
}
