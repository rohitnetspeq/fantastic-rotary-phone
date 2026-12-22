namespace ATOGRegistration.Payment
{
    /// <summary>Configuration section "Payment".</summary>
    public class PaymentOptions
    {
        public const string Section = "Payment";

        /// <summary>
        /// Origins the gateway may return the payer to (e.g. "https://sdmis.sikkim.gov.in"). Empty: any absolute
        /// http(s) URL is accepted (development only).
        /// </summary>
        public List<string> AllowedReturnOrigins { get; set; } = new();

        /// <summary>
        /// The API's public address (e.g. "https://api.sdmis.sikkim.gov.in"), for the full webhook URL shown on each
        /// gateway account; an account may set its own. Empty: only the webhook path is shown.
        /// </summary>
        public string? PublicApiUrl { get; set; }

        /// <summary>An unfinished transaction the gateway knows nothing about is cancelled after this many minutes.</summary>
        public int AbandonAfterMinutes { get; set; } = 180;

        /// <summary>
        /// "Payment:DuplicateReceipts": where a bank receipt (BR) number may be used once — Global (default: on any other
        /// payment, of any service), Service (within the same service only) or Off. Receipts awaiting verification and
        /// accepted ones count; rejected ones do not. Spaces, '-' and '/' and letter case are ignored when comparing.
        /// </summary>
        public string DuplicateReceipts { get; set; } = DuplicateReceiptScopes.Global;

        public PaymentWorkerOptions Worker { get; set; } = new();

        /// <summary>
        /// "Payment:Gateways:&lt;Easebuzz|Razorpay|BillDesk|Sbs&gt;:&lt;Test|Live&gt;": the gateways' standard URLs. A URL left out
        /// is the built-in one; a gateway account may set its own.
        /// </summary>
        public Dictionary<string, GatewayModeUrls> Gateways { get; set; } = new(StringComparer.OrdinalIgnoreCase);
    }

    public static class DuplicateReceiptScopes
    {
        public const string Global = "Global";
        public const string Service = "Service";
        public const string Off = "Off";
    }

    /// <summary>A gateway's standard URLs per mode.</summary>
    public class GatewayModeUrls
    {
        public GatewayEndpointUrls? Test { get; set; }
        public GatewayEndpointUrls? Live { get; set; }
    }

    /// <summary>API: Easebuzz payment API, Razorpay / BillDesk API. Payment page: Easebuzz page, Razorpay checkout script. Status: Easebuzz status API.</summary>
    public class GatewayEndpointUrls
    {
        public string? ApiUrl { get; set; }
        public string? PaymentPageUrl { get; set; }
        public string? StatusApiUrl { get; set; }
    }

    /// <summary>"Payment:Worker": the background status check of unfinished transactions and retried host notifications.</summary>
    public class PaymentWorkerOptions
    {
        public bool Enabled { get; set; } = true;
        public int IntervalSeconds { get; set; } = 300;

        /// <summary>Transactions are checked from this age on (gives the payer time to finish).</summary>
        public int CheckAfterMinutes { get; set; } = 10;

        /// <summary>Unfinished transactions older than this are left to an administrator.</summary>
        public int StopCheckingAfterDays { get; set; } = 3;

        public int BatchSize { get; set; } = 50;
    }
}
