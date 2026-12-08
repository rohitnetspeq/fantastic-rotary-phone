using ATOGRegistration.Payment.Models.Enums;

namespace ATOGRegistration.Payment.Models.Entities
{
    /// <summary>
    /// The gateway account a service is paid into (one per service). Secrets are stored encrypted with ASP.NET Core
    /// Data Protection and never leave the server.
    /// </summary>
    public class utblPayMerchant
    {
        public int Id { get; set; }

        /// <summary>
        /// The account's code: names it in the webhook URL (api/payments/webhook/&lt;gateway&gt;/&lt;code&gt;). Usually the
        /// first application type it collects for; the application types themselves are <see cref="Services"/>.
        /// </summary>
        public string ServiceCode { get; set; } = string.Empty;

        /// <summary>The application types (service codes) whose fees are paid into this account; each has one account.</summary>
        public List<utblPayMerchantService> Services { get; set; } = new();

        /// <summary>Shown to the payer and on the gateway page, e.g. "Social Welfare Department".</summary>
        public string DisplayName { get; set; } = string.Empty;

        public PayGateway Gateway { get; set; }
        public PayEnvironment Environment { get; set; }

        /// <summary>Easebuzz merchant key, Razorpay key id, BillDesk merchant id (mercid).</summary>
        public string MerchantKey { get; set; } = string.Empty;

        /// <summary>BillDesk client id.</summary>
        public string? ClientId { get; set; }

        /// <summary>Encrypted: Easebuzz salt, Razorpay key secret, BillDesk signing (HMAC) key.</summary>
        public string SecretProtected { get; set; } = string.Empty;

        /// <summary>Encrypted: Razorpay webhook secret.</summary>
        public string? WebhookSecretProtected { get; set; }

        /// <summary>Encrypted: BillDesk encryption key (symmetric JOSE). Empty: requests are only signed (HMAC).</summary>
        public string? EncryptionKeyProtected { get; set; }

        /// <summary>BillDesk key ids sent in the JOSE headers (kid), when BillDesk issued them.</summary>
        public string? SigningKeyId { get; set; }
        public string? EncryptionKeyId { get; set; }

        /// <summary>BillDesk item code (default DIRECT) or Easebuzz sub-merchant id.</summary>
        public string? ItemCode { get; set; }

        /// <summary>
        /// The payer's email / mobile when neither the form (utblPayServiceSettings) nor their profile has one (Easebuzz
        /// needs both), e.g. the department's.
        /// </summary>
        public string? DefaultEmail { get; set; }
        public string? DefaultPhone { get; set; }

        /// <summary>
        /// The gateway's URLs for this account (see GatewayUrls); empty: the gateway's standard URL for the mode.
        /// API: Easebuzz payment API, Razorpay / BillDesk API. Payment page: Easebuzz page, Razorpay checkout script.
        /// Status: Easebuzz transaction status (dashboard API).
        /// </summary>
        public string? ApiUrl { get; set; }
        public string? PaymentPageUrl { get; set; }
        public string? StatusApiUrl { get; set; }

        /// <summary>
        /// This site's address as the gateway should send the payer back to it (e.g. https://sdmis.sikkim.gov.in behind
        /// a proxy); empty: the address the payer used. Only the scheme, host and port of the return URL are replaced.
        /// </summary>
        public string? ReturnBaseUrl { get; set; }

        /// <summary>The API's public address, for the webhook URL to register with the gateway; empty: Payment:PublicApiUrl.</summary>
        public string? WebhookBaseUrl { get; set; }

        /// <summary>
        /// For PayGateway.Configured: how its API is called and read (ApiGatewayDefinition as JSON). No secrets: the
        /// definition refers to the account's encrypted keys as {secret} and {secret2}.
        /// </summary>
        public string? ApiConfigJson { get; set; }

        public bool IsActive { get; set; } = true;

        public string CreatedById { get; set; } = string.Empty;
        public DateTime CreatedOn { get; set; } = DateTime.UtcNow;
        public string? LastModifiedById { get; set; }
        public DateTime? LastModifiedOn { get; set; }
    }

    /// <summary>
    /// Payment settings of an application type: the form questions (paths like data.email) holding the payer's name,
    /// email and mobile, used before the payer's profile and the account's defaults.
    /// </summary>
    public class utblPayServiceSettings
    {
        public int Id { get; set; }
        public string ServiceCode { get; set; } = string.Empty;
        public string? PayerNameField { get; set; }
        public string? PayerEmailField { get; set; }
        public string? PayerPhoneField { get; set; }

        public string? LastModifiedById { get; set; }
        public DateTime? LastModifiedOn { get; set; }
    }

    /// <summary>An application type (service code) whose fees are paid into a gateway account.</summary>
    public class utblPayMerchantService
    {
        public int Id { get; set; }
        public int MerchantId { get; set; }
        public utblPayMerchant Merchant { get; set; } = null!;

        /// <summary>Unique: an application type pays into one account.</summary>
        public string ServiceCode { get; set; } = string.Empty;
    }

    /// <summary>
    /// One line of a service's fee. A purpose's fee is the sum of its active lines; lines for the application's
    /// district replace the general lines (DistrictID null) of the same purpose.
    /// </summary>
    public class utblPayFeeRule
    {
        public int Id { get; set; }
        public string ServiceCode { get; set; } = string.Empty;

        /// <summary>What is paid for; matches the Wait for Event step's event key (e.g. "payment", "licence-fee").</summary>
        public string Purpose { get; set; } = "payment";

        /// <summary>Null: every district without its own lines.</summary>
        public long? DistrictID { get; set; }

        public string Label { get; set; } = string.Empty;
        public FeeRuleKind Kind { get; set; } = FeeRuleKind.Fixed;

        /// <summary>Fixed: the amount. PerUnit: the rate. FromField: unused (0).</summary>
        public decimal Amount { get; set; }

        /// <summary>PerUnit/FromField: where the number is in the form data, e.g. "data.plotArea".</summary>
        public string? FieldPath { get; set; }

        /// <summary>Optional bounds of the line's amount.</summary>
        public decimal? MinAmount { get; set; }
        public decimal? MaxAmount { get; set; }

        /// <summary>
        /// Optional: the amount (Fixed), rate (PerUnit) or percentage (Percent) comes from the form instead of
        /// <see cref="Amount"/>, e.g. "data.ratePerSqFt" or a formula.
        /// </summary>
        public string? AmountFormula { get; set; }

        /// <summary>Optional: the minimum / maximum comes from the form (no answer: no bound) instead of MinAmount / MaxAmount.</summary>
        public string? MinFormula { get; set; }
        public string? MaxFormula { get; set; }

        /// <summary>Optional name other lines' formulas use for this line's amount (fee.&lt;code&gt;).</summary>
        public string? Code { get; set; }

        /// <summary>Optional formula: the line is charged only when it is true (e.g. data.category == 'Hotel').</summary>
        public string? AppliesWhen { get; set; }

        /// <summary>Formula: the amount. Percent: what the percentage is of (empty: the lines above).</summary>
        public string? Formula { get; set; }

        /// <summary>
        /// PriceList: [{ "value": "Hotel", "amount": 5000 }]. Slabs: [{ "upTo": 10, "amount": 1000, "perUnit": false }]
        /// (the last slab's upTo may be null: no limit).
        /// </summary>
        public string? TableJson { get; set; }

        /// <summary>Optional: the line is worked out for each row of this list in the form (row.&lt;field&gt;) and added up.</summary>
        public string? RowsPath { get; set; }

        /// <summary>
        /// Optional: the line reads a report form officers fill (e.g. the inspection report) instead of the application
        /// form: its fields (data.x, rows) are that form's latest save for the application; the application's answers
        /// stay readable as application.x. Empty: the application form.
        /// </summary>
        public string? SourceFormId { get; set; }

        public FeeAppliesTo AppliesTo { get; set; } = FeeAppliesTo.All;

        /// <summary>An officer may waive the line for an application (utblPayFeeWaivers), e.g. a late fee or penalty.</summary>
        public bool CanBeWaived { get; set; }

        public int SortOrder { get; set; }
        public bool IsActive { get; set; } = true;

        public string CreatedById { get; set; } = string.Empty;
        public DateTime CreatedOn { get; set; } = DateTime.UtcNow;
        public string? LastModifiedById { get; set; }
        public DateTime? LastModifiedOn { get; set; }
    }

    /// <summary>
    /// A fee stage of a service: when the applicant submits at <see cref="StageKey"/>, the fee of
    /// <see cref="Purpose"/> is collected first. One stage per service and key.
    /// </summary>
    public class utblPayCollectPoint
    {
        public int Id { get; set; }
        public string ServiceCode { get; set; } = string.Empty;

        /// <summary>
        /// "submit": the application's submission. Otherwise the workflow step id where the applicant acts (e.g.
        /// "saleDeed"), or a key a host page names itself.
        /// </summary>
        public string StageKey { get; set; } = SubmitStage;

        /// <summary>The fee lines charged (utblPayFeeRule.Purpose).</summary>
        public string Purpose { get; set; } = "payment";

        public PayCollectMode Mode { get; set; } = PayCollectMode.PayThenSubmit;

        /// <summary>
        /// The fee may be paid online, through the gateway account of the application type. Off with
        /// <see cref="AllowOffline"/> on: paid at the bank only, even where the type has a gateway account.
        /// </summary>
        public bool AllowOnline { get; set; } = true;

        /// <summary>
        /// The fee may also be paid offline (at the bank / treasury): the applicant uploads the receipt and may submit;
        /// an officer verifies it (a workflow step, or the payment register).
        /// </summary>
        public bool AllowOffline { get; set; }

        /// <summary>
        /// Offline: what the challan tells the bank, printed on it, e.g. bank and branch, account name and number, IFSC,
        /// head of account.
        /// </summary>
        public string? ChallanDetails { get; set; }

        /// <summary>Offline: days a challan can be paid at the bank (then a new one is generated).</summary>
        public int ChallanValidDays { get; set; } = 15;

        /// <summary>
        /// Offline, optional: a yearly last day no challan is valid past, as MM-dd (e.g. "03-31" when the fee changes on
        /// 1 April). The challan is valid for <see cref="ChallanValidDays"/> or until that day, whichever comes first.
        /// </summary>
        public string? ChallanEndsOn { get; set; }

        /// <summary>Shown to the applicant, e.g. "Spot verification fee" (empty: the fee's own name).</summary>
        public string? Label { get; set; }

        public bool IsActive { get; set; } = true;

        public string CreatedById { get; set; } = string.Empty;
        public DateTime CreatedOn { get; set; } = DateTime.UtcNow;
        public string? LastModifiedById { get; set; }
        public DateTime? LastModifiedOn { get; set; }

        public const string SubmitStage = "submit";
    }

    /// <summary>One payment attempt. A new attempt is created each time the payer starts paying.</summary>
    public class utblPayTransaction
    {
        public Guid Id { get; set; } = Guid.NewGuid();

        /// <summary>Our order/transaction id sent to the gateway (unique, gateway-safe characters).</summary>
        public string OrderId { get; set; } = string.Empty;

        public string ServiceCode { get; set; } = string.Empty;
        public string SubjectId { get; set; } = string.Empty;
        public string? SubjectNumber { get; set; }
        public string Purpose { get; set; } = "payment";

        public string PayerUserId { get; set; } = string.Empty;
        public string PayerName { get; set; } = string.Empty;
        public string? PayerEmail { get; set; }
        public string? PayerPhone { get; set; }

        public decimal Amount { get; set; }
        public string Currency { get; set; } = "INR";

        /// <summary>The fee lines charged (JSON), as shown to the payer.</summary>
        public string BreakdownJson { get; set; } = "[]";

        /// <summary>The gateway account; null for an offline payment.</summary>
        public int? MerchantId { get; set; }
        public PayGateway Gateway { get; set; }
        public PayEnvironment Environment { get; set; }
        public PayStatus Status { get; set; } = PayStatus.Created;

        /// <summary>Razorpay order id, BillDesk bdorderid, Easebuzz access key.</summary>
        public string? GatewayOrderId { get; set; }

        /// <summary>Easebuzz easepayid, Razorpay payment id, BillDesk transactionid.</summary>
        public string? GatewayPaymentId { get; set; }
        public string? BankReference { get; set; }
        public string? PaymentMode { get; set; }
        public string? StatusMessage { get; set; }

        public DateTime CreatedOn { get; set; } = DateTime.UtcNow;
        public DateTime? CompletedOn { get; set; }
        public DateTime? LastCheckedOn { get; set; }
        public int CheckCount { get; set; }

        /// <summary>The host page the payer continues to after the result page.</summary>
        public string? ContinueUrl { get; set; }

        /// <summary>The fee stage the payment was started from (utblPayCollectPoint.StageKey), if any.</summary>
        public string? StageKey { get; set; }

        /// <summary>The stage submits the saved details once this payment succeeds (the host does it).</summary>
        public bool AutoSubmit { get; set; }

        /// <summary>
        /// Paid offline: <see cref="BankReference"/> is the bank receipt (BR / challan) number, the receipt is attached, and
        /// an officer verifies it (<see cref="PayStatus.AwaitingVerification"/> → Success or Rejected).
        /// </summary>
        public bool IsOffline { get; set; }

        /// <summary>Offline: the challan the bank receipt pays (utblPayChallans).</summary>
        public Guid? ChallanId { get; set; }
        public string? ChallanNumber { get; set; }

        /// <summary>Offline: the date on the receipt, and the bank / branch / treasury.</summary>
        public DateTime? OfflinePaidOn { get; set; }
        public string? OfflineBank { get; set; }

        /// <summary>Offline: the uploaded receipt (path as stored by the host) and its original name.</summary>
        public string? ReceiptPath { get; set; }
        public string? ReceiptName { get; set; }

        /// <summary>Offline: who accepted or rejected the receipt, and when.</summary>
        public string? VerifiedById { get; set; }
        public DateTime? VerifiedOn { get; set; }

        /// <summary>When the host was told about the successful payment (null: not yet, retried in the background).</summary>
        public DateTime? NotifiedOn { get; set; }
        public string? NotifyError { get; set; }

        /// <summary>External: who took the payment, as the service's code names it (e.g. "BillDesk SDK", "CSC Wallet").</summary>
        public string? ExternalProvider { get; set; }

        public byte[] RowVersion { get; set; } = Array.Empty<byte>();

        public virtual utblPayMerchant? Merchant { get; set; }
    }

    /// <summary>
    /// A challan (pay-in slip) for paying a fee offline: generated by the payer, printed and paid at the bank, then the
    /// bank receipt (BR) is uploaded against it. It fixes the amount; it can be paid until <see cref="ValidUntil"/>. A
    /// rejected receipt can be uploaded again against the same challan.
    /// </summary>
    public class utblPayChallan
    {
        public Guid Id { get; set; } = Guid.NewGuid();
        public string ChallanNumber { get; set; } = string.Empty;
        public string ServiceCode { get; set; } = string.Empty;
        public string SubjectId { get; set; } = string.Empty;
        public string? SubjectNumber { get; set; }
        public string? Title { get; set; }
        public string Purpose { get; set; } = string.Empty;
        public string? StageKey { get; set; }
        public string PayerUserId { get; set; } = string.Empty;
        public string PayerName { get; set; } = string.Empty;
        public decimal Amount { get; set; }
        public string Currency { get; set; } = "INR";

        /// <summary>The fee lines (FeeLineDto list as JSON).</summary>
        public string BreakdownJson { get; set; } = "[]";

        /// <summary>The fee stage's challan details when it was generated (bank, account, head of account).</summary>
        public string? Details { get; set; }

        public DateTime CreatedOn { get; set; } = DateTime.UtcNow;
        public DateTime ValidUntil { get; set; }

        /// <summary>The latest bank receipt uploaded against it.</summary>
        public Guid? TransactionId { get; set; }

        /// <summary>
        /// No longer to be paid: replaced by a newer challan, or the fee was paid another way (online, another receipt).
        /// No receipt can be uploaded against it.
        /// </summary>
        public DateTime? CancelledOn { get; set; }
        public string? CancelReason { get; set; }
    }

    /// <summary>
    /// A fee line waived for one record (e.g. the late fee of an application, by order): its fee leaves the line out
    /// while the waiver stands. Taken back by setting <see cref="RevokedOn"/>; history is kept.
    /// </summary>
    public class utblPayFeeWaiver
    {
        public long Id { get; set; }
        public string SubjectId { get; set; } = string.Empty;
        public string Purpose { get; set; } = string.Empty;
        public int FeeRuleId { get; set; }

        /// <summary>The line's label when it was waived.</summary>
        public string Label { get; set; } = string.Empty;

        /// <summary>The order reference or reason.</summary>
        public string Reason { get; set; } = string.Empty;

        public string WaivedById { get; set; } = string.Empty;
        public DateTime WaivedOn { get; set; } = DateTime.UtcNow;
        public string? RevokedById { get; set; }
        public DateTime? RevokedOn { get; set; }
    }

    /// <summary>
    /// A fee as an officer (or a service's own code) assessed it for one record: the charges and amounts it is made of,
    /// fixed until assessed again. Never changed: each assessment is a new row, the newest counts. A row without items
    /// takes the fee back to its fee lines.
    /// </summary>
    public class utblPayFeeAssessment
    {
        public long Id { get; set; }
        public string ServiceCode { get; set; } = string.Empty;
        public string SubjectId { get; set; } = string.Empty;
        public string Purpose { get; set; } = string.Empty;

        /// <summary>The items (FeeAssessmentItemDto[] as JSON); null: worked out from the fee lines again.</summary>
        public string? ItemsJson { get; set; }
        public decimal Total { get; set; }
        public string? Remarks { get; set; }

        /// <summary>Where it was assessed, e.g. the workflow step "Inspector: inspection and fee assessment".</summary>
        public string? StepName { get; set; }

        /// <summary>officer | integration | admin</summary>
        public string Source { get; set; } = "officer";
        public string AssessedById { get; set; } = string.Empty;
        public DateTime AssessedOn { get; set; } = DateTime.UtcNow;
    }

    /// <summary>Every message received from a gateway (secrets and card data are never stored).</summary>
    public class utblPayCallbackLog
    {
        public long Id { get; set; }
        public Guid? TransactionId { get; set; }
        public PayGateway Gateway { get; set; }
        public PayCallbackSource Source { get; set; }
        public string PayloadJson { get; set; } = "{}";

        /// <summary>The message's hash/signature was valid.</summary>
        public bool Verified { get; set; }
        public string? Note { get; set; }
        public DateTime ReceivedOn { get; set; } = DateTime.UtcNow;
    }
}
