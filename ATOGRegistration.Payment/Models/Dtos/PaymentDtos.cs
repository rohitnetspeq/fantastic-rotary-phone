using ATOGRegistration.Payment.Models.Enums;

namespace ATOGRegistration.Payment.Models.Dtos
{
    // ------------------------------------------------------------------ host adapters

    /// <summary>The application being paid for, as the host knows it.</summary>
    public class PaymentSubject
    {
        public string SubjectId { get; set; } = string.Empty;
        public string? SubjectNumber { get; set; }

        /// <summary>The service code: picks the merchant account and the fee lines.</summary>
        public string ServiceCode { get; set; } = string.Empty;

        /// <summary>Picks district-specific fee lines.</summary>
        public long? DistrictID { get; set; }

        /// <summary>Submitted form data (JSON) read by fee lines as "data.&lt;path&gt;".</summary>
        public string? DataJson { get; set; }

        /// <summary>
        /// A renewal of a licence: renewal-only fee lines are charged instead of new-only ones. For a renewal applied
        /// with a form of its own application type, <see cref="FeeServiceCode"/> is the licence's service.
        /// </summary>
        public bool IsRenewal { get; set; }

        /// <summary>The service whose fee lines are charged, when not <see cref="ServiceCode"/> (the merchant account's).</summary>
        public string? FeeServiceCode { get; set; }

        /// <summary>
        /// Other values fee formulas read by name, e.g. "renewal" → { daysLate, monthsLate, inGrace, … }. Values are
        /// decimal, string, bool, null, List&lt;object?&gt; or Dictionary&lt;string, object?&gt;.
        /// </summary>
        public Dictionary<string, object?> Variables { get; set; } = new(StringComparer.OrdinalIgnoreCase);

        /// <summary>
        /// Report forms officers filled for the record: form id → its latest save (JSON), read by fee lines that take
        /// their fields from that form (utblPayFeeRule.SourceFormId).
        /// </summary>
        public Dictionary<string, string> Reports { get; set; } = new(StringComparer.OrdinalIgnoreCase);

        /// <summary>What is paid for, shown on the gateway page, e.g. "Trade licence".</summary>
        public string? Title { get; set; }

        /// <summary>
        /// The steps the record's workflow is at now (node ids). A page that names no fee stage (e.g. a Wait for Event
        /// payment) takes the offline / online settings of the fee stage at one of these steps, so a service may
        /// collect the same fee at several steps with different settings.
        /// </summary>
        public List<string> OpenStageKeys { get; set; } = new();
    }

    public class PaymentPayer
    {
        public string UserId { get; set; } = string.Empty;
        public string Name { get; set; } = string.Empty;
        public string? Email { get; set; }
        public string? Phone { get; set; }
    }

    /// <summary>Sent to the host once per successful payment (retried until the host accepts it).</summary>
    public class PaymentSucceeded
    {
        public Guid TransactionId { get; set; }
        public string OrderId { get; set; } = string.Empty;
        public string ServiceCode { get; set; } = string.Empty;
        public string SubjectId { get; set; } = string.Empty;
        public string Purpose { get; set; } = string.Empty;
        public decimal Amount { get; set; }
        public PayGateway Gateway { get; set; }
        public string? GatewayPaymentId { get; set; }
        public string? BankReference { get; set; }
        public string PayerUserId { get; set; } = string.Empty;
        public DateTime PaidOn { get; set; }

        /// <summary>The fee stage the payment was started from, if any.</summary>
        public string? StageKey { get; set; }

        /// <summary>The stage submits the saved details now that the fee is paid (the host does it).</summary>
        public bool AutoSubmit { get; set; }

        /// <summary>Paid at the bank: an officer accepted the bank receipt (<see cref="BankReference"/>).</summary>
        public bool IsOffline { get; set; }
    }

    // ------------------------------------------------------------------ paying

    public class FeeLineDto
    {
        public string Label { get; set; } = string.Empty;
        public decimal Amount { get; set; }

        /// <summary>How it was worked out, e.g. "1,200 × ₹2.50".</summary>
        public string? Detail { get; set; }

        /// <summary>The fee line (utblPayFeeRules.Id) it comes from.</summary>
        public int? RuleId { get; set; }

        /// <summary>An officer may waive it (the line's "can be waived" setting).</summary>
        public bool CanBeWaived { get; set; }

        /// <summary>Waived: what it would have been (<see cref="Amount"/> is then 0), and the order / reason.</summary>
        public decimal? WaivedAmount { get; set; }
        public string? WaiverReason { get; set; }
    }

    /// <summary>What the payer is asked to pay, and whether they can pay now.</summary>
    public class FeeQuoteDto
    {
        public string SubjectId { get; set; } = string.Empty;
        public string? SubjectNumber { get; set; }
        public string? Title { get; set; }
        public string ServiceCode { get; set; } = string.Empty;
        public string Purpose { get; set; } = "payment";
        public List<FeeLineDto> Lines { get; set; } = new();
        public decimal Total { get; set; }

        /// <summary>The fee was worked out and nothing is due (no line applies, or they come to under ₹1).</summary>
        public bool NothingDue { get; set; }

        /// <summary>The lines are an officer's (or the service's own code's) assessment, not worked out from the fee lines.</summary>
        public bool IsAssessed { get; set; }

        /// <summary>Why the fee lines could not be worked out (e.g. an answer they need is missing), if so.</summary>
        public string? CalculationError { get; set; }

        public string Currency { get; set; } = "INR";
        public string? MerchantName { get; set; }
        public PayGateway? Gateway { get; set; }

        public bool CanPay { get; set; }

        /// <summary>Why paying is not possible now (already paid, nothing due, no gateway configured…).</summary>
        public string? Reason { get; set; }

        /// <summary>The successful payment, when already paid.</summary>
        public TransactionDto? Paid { get; set; }

        /// <summary>Earlier attempts, newest first.</summary>
        public List<TransactionDto> Attempts { get; set; } = new();

        /// <summary>The fee stage asked about, when it collects this purpose.</summary>
        public string? StageKey { get; set; }

        /// <summary>The stage submits the saved details once the fee is paid.</summary>
        public bool AutoSubmit { get; set; }

        /// <summary>The fee stage asked about accepts offline payment (bank receipt verified by an officer).</summary>
        public bool OfflineAllowed { get; set; }

        /// <summary>A bank receipt can be uploaded now (offline allowed, not paid, none awaiting verification).</summary>
        public bool CanPayOffline { get; set; }

        /// <summary>Why a receipt cannot be uploaded now (when offline is allowed).</summary>
        public string? OfflineReason { get; set; }

        /// <summary>The uploaded bank receipt an officer has not verified yet.</summary>
        public TransactionDto? AwaitingVerification { get; set; }

        /// <summary>The latest receipt the officer rejected, when nothing newer was uploaded (its remarks say why).</summary>
        public TransactionDto? LastRejected { get; set; }

        /// <summary>The payer's challan for this fee that a bank receipt can still be uploaded against, if any.</summary>
        public ChallanDto? Challan { get; set; }
    }

    /// <summary>A fee paid offline: the bank receipt the payer uploads (one receipt for the full amount).</summary>
    public class SubmitOfflinePaymentRequest
    {
        public string SubjectId { get; set; } = string.Empty;
        public string Purpose { get; set; } = "payment";

        /// <summary>The service when the paying page names it; null: the host works it out.</summary>
        public string? ServiceCode { get; set; }

        /// <summary>The fee stage paying for; it must accept offline payment.</summary>
        public string? StageKey { get; set; }

        /// <summary>The challan paid at the bank (GenerateChallanAsync); required.</summary>
        public Guid? ChallanId { get; set; }

        /// <summary>The bank receipt (BR) number.</summary>
        public string ReceiptNumber { get; set; } = string.Empty;
        public DateTime? PaidOn { get; set; }
        public string? Bank { get; set; }

        /// <summary>The amount on the receipt; must be the full fee.</summary>
        public decimal? Amount { get; set; }

        /// <summary>The receipt as stored by the host (its upload path) and the name it had.</summary>
        public string ReceiptPath { get; set; } = string.Empty;
        public string? ReceiptName { get; set; }

        /// <summary>Where the payer continues afterwards (a page of the host).</summary>
        public string? ContinueUrl { get; set; }
    }

    /// <summary>An officer accepts (the fee is paid) or rejects (remarks required) an uploaded bank receipt.</summary>
    public class VerifyOfflinePaymentRequest
    {
        public Guid TransactionId { get; set; }
        public bool Approve { get; set; }
        public string? Remarks { get; set; }

        /// <summary>A rejection is sent to the payer (IOfflineReceiptRejectedHandler); false when the caller tells them itself (e.g. the workflow returns the application).</summary>
        public bool NotifyPayer { get; set; } = true;
    }

    /// <summary>Generates (or returns the still valid) challan for paying a fee offline.</summary>
    public class GenerateChallanRequest
    {
        public string SubjectId { get; set; } = string.Empty;
        public string Purpose { get; set; } = "payment";
        public string? ServiceCode { get; set; }
        public string? StageKey { get; set; }
    }

    /// <summary>A challan (pay-in slip): printed, paid at the bank, then its bank receipt is uploaded.</summary>
    public class ChallanDto
    {
        public Guid Id { get; set; }
        public string ChallanNumber { get; set; } = string.Empty;
        public string ServiceCode { get; set; } = string.Empty;
        public string SubjectId { get; set; } = string.Empty;
        public string? SubjectNumber { get; set; }
        public string? Title { get; set; }
        public string Purpose { get; set; } = string.Empty;
        public string? StageKey { get; set; }
        public string PayerName { get; set; } = string.Empty;
        public decimal Amount { get; set; }
        public string Currency { get; set; } = "INR";
        public List<FeeLineDto> Lines { get; set; } = new();
        public string? Details { get; set; }
        public DateTime CreatedOn { get; set; }
        public DateTime ValidUntil { get; set; }

        /// <summary>Past its last day: not to be paid at the bank any more (an earlier receipt may still be re-uploaded).</summary>
        public bool IsExpired { get; set; }
        public Guid? TransactionId { get; set; }

        /// <summary>Replaced by a newer challan or the fee paid another way: not to be paid at the bank.</summary>
        public bool IsCancelled { get; set; }
        public string? CancelReason { get; set; }
    }

    /// <summary>An officer did not accept a bank receipt: the payer is to upload a valid one.</summary>
    public class OfflineReceiptRejected
    {
        public Guid TransactionId { get; set; }
        public string ServiceCode { get; set; } = string.Empty;
        public string SubjectId { get; set; } = string.Empty;
        public string? SubjectNumber { get; set; }
        public string Purpose { get; set; } = string.Empty;
        public string? StageKey { get; set; }
        public string PayerUserId { get; set; } = string.Empty;
        public string? ReceiptNumber { get; set; }
        public string? ChallanNumber { get; set; }
        public decimal Amount { get; set; }
        public string Remarks { get; set; } = string.Empty;
    }

    public class InitiatePaymentRequest
    {
        public string SubjectId { get; set; } = string.Empty;
        public string Purpose { get; set; } = "payment";

        /// <summary>The service (merchant account and fee) when the paying page names it; null: the host works it out.</summary>
        public string? ServiceCode { get; set; }

        /// <summary>Where the payer continues after the result page (a page of the host, e.g. the page that offered "Pay").</summary>
        public string? ContinueUrl { get; set; }

        /// <summary>The fee stage paying for (see utblPayCollectPoint); recorded when that stage collects this purpose.</summary>
        public string? StageKey { get; set; }

        /// <summary>Absolute URL the gateway returns the payer to; "{id}" is replaced by the transaction id.</summary>
        public string ReturnUrl { get; set; } = string.Empty;

        /// <summary>The payer's browser (BillDesk requires them).</summary>
        public string? ClientIp { get; set; }
        public string? UserAgent { get; set; }
    }

    /// <summary>How the browser continues to the gateway.</summary>
    public class CheckoutDto
    {
        public Guid TransactionId { get; set; }
        public string OrderId { get; set; } = string.Empty;
        public decimal Amount { get; set; }

        /// <summary>"redirect" (GET Url), "post" (auto-submit Fields to Url) or "razorpay" (open Razorpay Checkout with Options).</summary>
        public string Mode { get; set; } = CheckoutModes.Redirect;
        public string Url { get; set; } = string.Empty;
        public Dictionary<string, string> Fields { get; set; } = new();

        /// <summary>Razorpay Checkout options (JSON object) for checkout.js.</summary>
        public string? Options { get; set; }
    }

    public static class CheckoutModes
    {
        public const string Redirect = "redirect";
        public const string Post = "post";
        public const string Razorpay = "razorpay";
    }

    /// <summary>What a gateway sent: form fields (browser return) or a raw body with headers (webhook).</summary>
    public class GatewayMessage
    {
        public Dictionary<string, string> Fields { get; set; } = new(StringComparer.OrdinalIgnoreCase);
        public string? Body { get; set; }
        public Dictionary<string, string> Headers { get; set; } = new(StringComparer.OrdinalIgnoreCase);
    }

    /// <summary>
    /// Where the unpaid fee of a record stands, for lists (e.g. "Payment failed: retry"). None when every fee tried is
    /// paid or nothing was tried.
    /// </summary>
    public class SubjectPaymentStateDto
    {
        /// <summary>One of <see cref="SubjectPaymentStates"/>.</summary>
        public string State { get; set; } = string.Empty;
        public string Purpose { get; set; } = string.Empty;
        public string Text { get; set; } = string.Empty;
        public string? ReceiptNumber { get; set; }

        /// <summary>The officer's remarks on a rejected receipt, or the gateway's message on a failed payment.</summary>
        public string? Remarks { get; set; }
    }

    public static class SubjectPaymentStates
    {
        public const string ReceiptRejected = "receiptRejected";
        public const string Failed = "failed";
        public const string Cancelled = "cancelled";
        public const string AwaitingConfirmation = "awaitingConfirmation";
        public const string AwaitingVerification = "awaitingVerification";

        /// <summary>Application status shown while a bank receipt (fee paid offline) waits for an officer.</summary>
        public const string AwaitingVerificationStatus = "Offline payment – verification pending";

        /// <summary>Most pressing first: something the payer has to do, then what they wait for.</summary>
        public static int Rank(string state) => state switch
        {
            ReceiptRejected => 0,
            Failed => 1,
            Cancelled => 2,
            AwaitingConfirmation => 3,
            _ => 4
        };

        /// <summary>Badge colour of the state.</summary>
        public static string Color(string state) => state switch
        {
            ReceiptRejected or Failed => "danger",
            Cancelled or AwaitingConfirmation => "warning",
            _ => "info"
        };
    }

    public class TransactionDto
    {
        public Guid Id { get; set; }
        public string OrderId { get; set; } = string.Empty;
        public string ServiceCode { get; set; } = string.Empty;
        public string SubjectId { get; set; } = string.Empty;
        public string? SubjectNumber { get; set; }
        public string Purpose { get; set; } = string.Empty;
        public string PayerName { get; set; } = string.Empty;
        public decimal Amount { get; set; }
        public string Currency { get; set; } = "INR";
        public List<FeeLineDto> Lines { get; set; } = new();
        public PayGateway Gateway { get; set; }

        /// <summary>External payments: who took it (e.g. "CSC Wallet").</summary>
        public string? ExternalProvider { get; set; }
        public PayEnvironment Environment { get; set; }
        public PayStatus Status { get; set; }
        public string? GatewayPaymentId { get; set; }
        public string? BankReference { get; set; }
        public string? PaymentMode { get; set; }
        public string? StatusMessage { get; set; }
        public DateTime CreatedOn { get; set; }
        public DateTime? CompletedOn { get; set; }
        public DateTime? NotifiedOn { get; set; }
        public string? NotifyError { get; set; }
        public string? ContinueUrl { get; set; }
        public string? StageKey { get; set; }
        public bool AutoSubmit { get; set; }

        /// <summary>Paid offline: BankReference is the receipt number; see the fields below.</summary>
        public bool IsOffline { get; set; }
        public Guid? ChallanId { get; set; }
        public string? ChallanNumber { get; set; }
        public DateTime? OfflinePaidOn { get; set; }
        public string? OfflineBank { get; set; }
        public string? ReceiptPath { get; set; }
        public string? ReceiptName { get; set; }
        public string? VerifiedById { get; set; }
        public DateTime? VerifiedOn { get; set; }
    }

    // ------------------------------------------------------------------ administration

    public class MerchantDto
    {
        public int Id { get; set; }

        /// <summary>The account's code (in its webhook URL).</summary>
        public string ServiceCode { get; set; } = string.Empty;

        /// <summary>The application types whose fees are paid into this account.</summary>
        public List<string> ServiceCodes { get; set; } = new();

        public string? DefaultEmail { get; set; }
        public string? DefaultPhone { get; set; }

        public string DisplayName { get; set; } = string.Empty;
        public PayGateway Gateway { get; set; }
        public PayEnvironment Environment { get; set; }
        public string MerchantKey { get; set; } = string.Empty;
        public string? ClientId { get; set; }
        public bool HasSecret { get; set; }
        public bool HasWebhookSecret { get; set; }
        public bool HasEncryptionKey { get; set; }
        public string? SigningKeyId { get; set; }
        public string? EncryptionKeyId { get; set; }
        public string? ItemCode { get; set; }
        /// <summary>The gateway URLs of the account; empty: the gateway's standard URL for the mode (GatewayUrls).</summary>
        public string? ApiUrl { get; set; }
        public string? PaymentPageUrl { get; set; }
        public string? StatusApiUrl { get; set; }

        /// <summary>This site's address for the payer's return; empty: the address the payer used.</summary>
        public string? ReturnBaseUrl { get; set; }

        /// <summary>The API's public address for the webhook URL; empty: Payment:PublicApiUrl.</summary>
        public string? WebhookBaseUrl { get; set; }

        /// <summary>For a configured API gateway: its definition (ApiGatewayDefinition JSON).</summary>
        public string? ApiConfig { get; set; }
        public bool IsActive { get; set; }

        /// <summary>Where to point the gateway's webhook (relative to the API).</summary>
        public string WebhookPath { get; set; } = string.Empty;

        /// <summary>The full webhook URL when the API's public address is known (the account's, else Payment:PublicApiUrl).</summary>
        public string? WebhookUrl { get; set; }
    }

    /// <summary>Secrets left empty keep the stored value.</summary>
    public class SaveMerchantRequest
    {
        /// <summary>The account's code (in its webhook URL); fixed once saved.</summary>
        public string ServiceCode { get; set; } = string.Empty;

        /// <summary>The application types it collects for; null: only <see cref="ServiceCode"/>.</summary>
        public List<string>? ServiceCodes { get; set; }

        /// <summary>The payer's email / mobile when neither the form nor their profile has one.</summary>
        public string? DefaultEmail { get; set; }
        public string? DefaultPhone { get; set; }

        public string DisplayName { get; set; } = string.Empty;
        public PayGateway Gateway { get; set; }
        public PayEnvironment Environment { get; set; }
        public string MerchantKey { get; set; } = string.Empty;
        public string? ClientId { get; set; }
        public string? Secret { get; set; }
        public string? WebhookSecret { get; set; }
        public string? EncryptionKey { get; set; }

        /// <summary>True removes the stored BillDesk encryption key (back to signed-only requests).</summary>
        public bool ClearEncryptionKey { get; set; }
        public string? SigningKeyId { get; set; }
        public string? EncryptionKeyId { get; set; }
        public string? ItemCode { get; set; }
        /// <summary>The gateway URLs of the account; empty: the gateway's standard URL for the mode (GatewayUrls).</summary>
        public string? ApiUrl { get; set; }
        public string? PaymentPageUrl { get; set; }
        public string? StatusApiUrl { get; set; }

        /// <summary>This site's address for the payer's return; empty: the address the payer used.</summary>
        public string? ReturnBaseUrl { get; set; }

        /// <summary>The API's public address for the webhook URL; empty: Payment:PublicApiUrl.</summary>
        public string? WebhookBaseUrl { get; set; }

        /// <summary>For a configured API gateway: its definition (ApiGatewayDefinition JSON).</summary>
        public string? ApiConfig { get; set; }
        public bool IsActive { get; set; } = true;
    }

    /// <summary>A gateway's standard URLs in a mode (null: the gateway has no such URL).</summary>
    public class GatewayUrlsDto
    {
        public PayGateway Gateway { get; set; }
        public PayEnvironment Environment { get; set; }
        public string? ApiUrl { get; set; }
        public string? PaymentPageUrl { get; set; }
        public string? StatusApiUrl { get; set; }
    }

    /// <summary>The form questions holding the payer's details for an application type (see utblPayServiceSettings).</summary>
    public class PayerFieldsDto
    {
        public string ServiceCode { get; set; } = string.Empty;
        public string? PayerNameField { get; set; }
        public string? PayerEmailField { get; set; }
        public string? PayerPhoneField { get; set; }
    }

    public class FeeRuleDto
    {
        public int Id { get; set; }
        public string ServiceCode { get; set; } = string.Empty;
        public string Purpose { get; set; } = "payment";
        public long? DistrictID { get; set; }
        public string Label { get; set; } = string.Empty;
        public FeeRuleKind Kind { get; set; }
        public decimal Amount { get; set; }
        public string? FieldPath { get; set; }
        public decimal? MinAmount { get; set; }
        public decimal? MaxAmount { get; set; }
        public string? Code { get; set; }
        public string? AppliesWhen { get; set; }
        public string? Formula { get; set; }
        public string? TableJson { get; set; }
        public string? RowsPath { get; set; }
        public string? SourceFormId { get; set; }
        public FeeAppliesTo AppliesTo { get; set; }
        public string? AmountFormula { get; set; }
        public string? MinFormula { get; set; }
        public string? MaxFormula { get; set; }
        public int SortOrder { get; set; }
        public bool IsActive { get; set; }

        /// <summary>An officer may waive the line for an application (e.g. a late fee or penalty), with a reason.</summary>
        public bool CanBeWaived { get; set; }
    }

    public class SaveFeeRuleRequest
    {
        public string ServiceCode { get; set; } = string.Empty;
        public string Purpose { get; set; } = "payment";
        public long? DistrictID { get; set; }
        public string Label { get; set; } = string.Empty;
        public FeeRuleKind Kind { get; set; } = FeeRuleKind.Fixed;
        public decimal Amount { get; set; }
        public string? FieldPath { get; set; }
        public decimal? MinAmount { get; set; }
        public decimal? MaxAmount { get; set; }
        public string? Code { get; set; }
        public string? AppliesWhen { get; set; }
        public string? Formula { get; set; }
        public string? TableJson { get; set; }
        public string? RowsPath { get; set; }
        public string? SourceFormId { get; set; }
        public FeeAppliesTo AppliesTo { get; set; }
        public string? AmountFormula { get; set; }
        public string? MinFormula { get; set; }
        public string? MaxFormula { get; set; }
        public int SortOrder { get; set; }
        public bool IsActive { get; set; } = true;
        public bool CanBeWaived { get; set; }
    }

    /// <summary>
    /// Waives fee lines of a record's fee (lines that can be waived), or takes waivers back (<see cref="Revoke"/>).
    /// Whether the user may waive is for the caller to decide (e.g. a workflow button).
    /// </summary>
    public class WaiveFeeRequest
    {
        public string SubjectId { get; set; } = string.Empty;
        public string Purpose { get; set; } = "payment";
        public string? ServiceCode { get; set; }
        public List<int> RuleIds { get; set; } = new();

        /// <summary>The order reference or reason (required).</summary>
        public string? Reason { get; set; }

        /// <summary>Take the waivers of these lines back instead.</summary>
        public bool Revoke { get; set; }

        /// <summary>Only check that it can be done (nothing is saved), e.g. before the workflow button is taken.</summary>
        public bool ValidateOnly { get; set; }
    }

    /// <summary>A fee line waived for a record.</summary>
    public class FeeWaiverDto
    {
        public long Id { get; set; }
        public string SubjectId { get; set; } = string.Empty;
        public string Purpose { get; set; } = string.Empty;
        public int FeeRuleId { get; set; }
        public string Label { get; set; } = string.Empty;
        public string Reason { get; set; } = string.Empty;
        public string WaivedById { get; set; } = string.Empty;
        public DateTime WaivedOn { get; set; }
        public DateTime? RevokedOn { get; set; }
    }

    /// <summary>A fee stage of a service (see utblPayCollectPoint).</summary>
    public class CollectPointDto
    {
        public int Id { get; set; }
        public string ServiceCode { get; set; } = string.Empty;
        public string StageKey { get; set; } = "submit";
        public string Purpose { get; set; } = "payment";
        public PayCollectMode Mode { get; set; }
        public string? Label { get; set; }
        public bool IsActive { get; set; }

        /// <summary>The fee may be paid online (when the application type has an active gateway account).</summary>
        public bool AllowOnline { get; set; } = true;

        /// <summary>The fee may also be paid offline (bank receipt verified by an officer).</summary>
        public bool AllowOffline { get; set; }

        /// <summary>Offline: printed on the challan (bank, account, IFSC, head of account), and how long it can be paid.</summary>
        public string? ChallanDetails { get; set; }
        public int ChallanValidDays { get; set; } = 15;

        /// <summary>Offline, optional: yearly last day of any challan (MM-dd, e.g. "03-31").</summary>
        public string? ChallanEndsOn { get; set; }

        /// <summary>
        /// The stage collects something: active fee lines for the purpose, and an active gateway account or offline
        /// payment allowed.
        /// </summary>
        public bool Payable { get; set; }

        /// <summary>The stage takes online payment and the service has an active gateway account.</summary>
        public bool Online { get; set; }
    }

    public class SaveCollectPointRequest
    {
        public string ServiceCode { get; set; } = string.Empty;
        public string StageKey { get; set; } = "submit";
        public string Purpose { get; set; } = "payment";
        public PayCollectMode Mode { get; set; } = PayCollectMode.PayThenSubmit;
        public string? Label { get; set; }
        public bool IsActive { get; set; } = true;
        public bool AllowOnline { get; set; } = true;
        public bool AllowOffline { get; set; }
        public string? ChallanDetails { get; set; }
        public int ChallanValidDays { get; set; } = 15;
        public string? ChallanEndsOn { get; set; }
    }

    /// <summary>Tries the fee lines against a sample of form data without saving anything.</summary>
    public class FeePreviewRequest
    {
        public string ServiceCode { get; set; } = string.Empty;
        public string Purpose { get; set; } = "payment";
        public long? DistrictID { get; set; }
        public string? DataJson { get; set; }

        /// <summary>Work it out as a renewal (renewal-only lines charged, new-only lines not).</summary>
        public bool IsRenewal { get; set; }

        /// <summary>Other values the formulas read, as JSON, e.g. {"renewal": {"daysLate": 40}} (the host may add them).</summary>
        public string? VariablesJson { get; set; }

        /// <summary>Sample answers of the report form for lines that read one (empty: <see cref="DataJson"/>).</summary>
        public string? ReportDataJson { get; set; }
    }

    public class TransactionQuery
    {
        public string? ServiceCode { get; set; }
        public PayStatus? Status { get; set; }

        /// <summary>Order id, application number, gateway payment id or payer name.</summary>
        public string? Search { get; set; }
        public int Page { get; set; } = 1;
        public int PageSize { get; set; } = 25;
    }

    /// <summary>
    /// What the public verification page shows for a payment receipt or challan reference (no personal details beyond a
    /// masked payer name): payment (order / gateway / bank receipt number) or challan.
    /// </summary>
    public class PaymentProofDto
    {
        /// <summary>payment | challan</summary>
        public string Kind { get; set; } = "payment";
        public string Reference { get; set; } = string.Empty;
        public string ServiceCode { get; set; } = string.Empty;
        public string? SubjectNumber { get; set; }
        public string PayerName { get; set; } = string.Empty;
        public decimal Amount { get; set; }

        /// <summary>Paid | Bank receipt being verified | … ; for a challan: Valid until … | Expired | Cancelled | Paid.</summary>
        public string State { get; set; } = string.Empty;
        public bool IsValid { get; set; }
        public DateTime? On { get; set; }
        public string? Mode { get; set; }
    }

    /// <summary>Collections by fee line over a period (successful payments, by when they were completed).</summary>
    public class CollectionsQuery
    {
        public string? ServiceCode { get; set; }
        public string? Purpose { get; set; }

        /// <summary>From / to (dates, inclusive); default: this month.</summary>
        public DateTime? From { get; set; }
        public DateTime? To { get; set; }
    }

    /// <summary>One fee line of one service and fee: what was collected (online, at the bank) and waived.</summary>
    public class CollectionRowDto
    {
        public string ServiceCode { get; set; } = string.Empty;
        public string Purpose { get; set; } = string.Empty;
        public string Line { get; set; } = string.Empty;
        public int Payments { get; set; }
        public decimal Online { get; set; }
        public decimal Offline { get; set; }
        public decimal Collected => Online + Offline;
        public decimal Waived { get; set; }
    }

    public class CollectionsReportDto
    {
        public DateTime From { get; set; }
        public DateTime To { get; set; }
        public List<CollectionRowDto> Rows { get; set; } = new();
        public int Payments { get; set; }
        public decimal Collected { get; set; }
        public decimal Waived { get; set; }
    }

    public class TransactionPage
    {
        public List<TransactionDto> Items { get; set; } = new();
        public int Total { get; set; }
        public int Page { get; set; }
        public int PageSize { get; set; }
    }
}

namespace ATOGRegistration.Payment.Models.Dtos
{
    /// <summary>A payment the service's own code took, recorded so fees, receipts and the workflow see it (IPaymentService.RecordExternalAsync).</summary>
    public class RecordExternalPaymentRequest
    {
        /// <summary>The application.</summary>
        public string SubjectId { get; set; } = string.Empty;

        /// <summary>The application type (default: the application's own).</summary>
        public string? ServiceCode { get; set; }

        /// <summary>The fee's purpose, as the fee stages and the workflow's Wait for Event name it (e.g. application-fee).</summary>
        public string Purpose { get; set; } = string.Empty;
        public decimal Amount { get; set; }

        /// <summary>Who took it (e.g. "BillDesk SDK", "CSC Wallet").</summary>
        public string Provider { get; set; } = string.Empty;

        /// <summary>The service's own payment code, unique (e.g. the BillDesk orderid); sent again it updates the same payment.</summary>
        public string OrderId { get; set; } = string.Empty;

        /// <summary>The provider's transaction id, the bank reference and the mode (UPI, card…), when known.</summary>
        public string? GatewayPaymentId { get; set; }
        public string? BankReference { get; set; }
        public string? PaymentMode { get; set; }

        /// <summary>Pending, Success, Failed or Cancelled.</summary>
        public ATOGRegistration.Payment.Models.Enums.PayStatus Status { get; set; } = ATOGRegistration.Payment.Models.Enums.PayStatus.Success;
        public DateTime? PaidOn { get; set; }
        public string? Message { get; set; }

        /// <summary>Who paid (default: the user who records it); their name as the receipt shows it.</summary>
        public string? PayerUserId { get; set; }
        public string? PayerName { get; set; }
        public string? Description { get; set; }

        /// <summary>The fee stage it pays, and whether its success submits the saved application ("pay &amp; submit").</summary>
        public string? StageKey { get; set; }
        public bool AutoSubmit { get; set; }
    }
}
