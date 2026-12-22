using System.ComponentModel.DataAnnotations;

namespace ATOGRegistration.Application.DTOs
{
    // ------------------------------------------------------------------ Admin → Payments forms
    // Static rules here (unobtrusive on the client, ModelState on the server); rules that depend on other fields
    // (e.g. the secret of a new account, the BillDesk client id) are checked by the payment API.

    /// <summary>Gateway account dialog. Secrets left empty keep the stored value.</summary>
    public class PaymentMerchantFormDto
    {
        public int? Id { get; set; }

        /// <summary>The account's code, in its webhook URL; fixed once saved. Empty: the first application type ticked.</summary>
        [Display(Name = "Account code (in the webhook URL)")]
        [RegularExpression("^[A-Za-z0-9_-]{2,50}$", ErrorMessage = "Use 2-50 letters, digits, '-' or '_'.")]
        public string? ServiceCode { get; set; }

        /// <summary>The application types (service codes) whose fees are paid into this account.</summary>
        public List<string> ServiceCodes { get; set; } = new();

        /// <summary>Other codes, comma separated: pages using the payment box with their own service code.</summary>
        [Display(Name = "Default email")]
        [EmailAddress(ErrorMessage = "Enter an email address.")]
        [StringLength(200, ErrorMessage = "At most 200 characters.")]
        public string? DefaultEmail { get; set; }

        [Display(Name = "Default mobile")]
        [RegularExpression(@"^[0-9+\s-]{10,20}$", ErrorMessage = "Enter a 10-digit mobile number.")]
        public string? DefaultPhone { get; set; }

        [Display(Name = "Other codes (pages with the payment box)")]
        [StringLength(500, ErrorMessage = "At most 500 characters.")]
        [RegularExpression(@"^[A-Za-z0-9_,\s-]*$", ErrorMessage = "Codes of letters, digits, '-' or '_', separated by commas.")]
        public string? OtherServiceCodes { get; set; }

        [Display(Name = "Name shown to payers")]
        [Required(ErrorMessage = "Enter the name shown to payers.")]
        [StringLength(200, ErrorMessage = "At most 200 characters.")]
        public string DisplayName { get; set; } = string.Empty;

        /// <summary>1 Easebuzz, 2 Razorpay, 3 BillDesk, 4 State Bank of Sikkim, 10 configured bank API.</summary>
        [Range(1, 10, ErrorMessage = "Choose the gateway.")]
        public int Gateway { get; set; } = 1;

        /// <summary>0 test, 1 live.</summary>
        [Display(Name = "Mode")]
        [Range(0, 1, ErrorMessage = "Choose the mode.")]
        public int Environment { get; set; }

        [Display(Name = "Merchant key")]
        [Required(ErrorMessage = "Enter the merchant key / key id / merchant id.")]
        [StringLength(100, ErrorMessage = "At most 100 characters.")]
        public string MerchantKey { get; set; } = string.Empty;

        [Display(Name = "Client id")]
        [StringLength(100, ErrorMessage = "At most 100 characters.")]
        public string? ClientId { get; set; }

        [StringLength(500, ErrorMessage = "At most 500 characters.")]
        public string? Secret { get; set; }

        [Display(Name = "Webhook secret")]
        [StringLength(500, ErrorMessage = "At most 500 characters.")]
        public string? WebhookSecret { get; set; }

        [Display(Name = "Encryption key")]
        [StringLength(64, ErrorMessage = "At most 64 characters.")]
        public string? EncryptionKey { get; set; }

        public bool ClearEncryptionKey { get; set; }

        [Display(Name = "Signing key id")]
        [StringLength(100, ErrorMessage = "At most 100 characters.")]
        public string? SigningKeyId { get; set; }

        [Display(Name = "Encryption key id")]
        [StringLength(100, ErrorMessage = "At most 100 characters.")]
        public string? EncryptionKeyId { get; set; }

        [StringLength(50, ErrorMessage = "At most 50 characters.")]
        public string? ItemCode { get; set; }

        // Gateway URLs: empty uses the gateway's standard URL for the mode (checked by the payment API)
        [Display(Name = "API URL")]
        [StringLength(500, ErrorMessage = "At most 500 characters.")]
        public string? ApiUrl { get; set; }

        [Display(Name = "Payment page URL")]
        [StringLength(500, ErrorMessage = "At most 500 characters.")]
        public string? PaymentPageUrl { get; set; }

        [Display(Name = "Status URL")]
        [StringLength(500, ErrorMessage = "At most 500 characters.")]
        public string? StatusApiUrl { get; set; }

        [Display(Name = "Return address (this site)")]
        [StringLength(500, ErrorMessage = "At most 500 characters.")]
        public string? ReturnBaseUrl { get; set; }

        [Display(Name = "Webhook base (the API's public address)")]
        [StringLength(500, ErrorMessage = "At most 500 characters.")]
        public string? WebhookBaseUrl { get; set; }

        /// <summary>For a configured API gateway (Gateway 10): how its API is called and read (JSON).</summary>
        [Display(Name = "API configuration")]
        [StringLength(20000, ErrorMessage = "At most 20,000 characters.")]
        public string? ApiConfig { get; set; }

        [Display(Name = "Active")]
        public bool IsActive { get; set; } = true;

        // Stored-secret flags (from the API; shown as hints)
        public bool HasSecret { get; set; }
        public bool HasWebhookSecret { get; set; }
        public bool HasEncryptionKey { get; set; }
    }

    /// <summary>Fee line dialog.</summary>
    public class PaymentFeeRuleFormDto
    {
        public int? Id { get; set; }

        [Required(ErrorMessage = "Choose the service.")]
        public string ServiceCode { get; set; } = string.Empty;

        [Display(Name = "Purpose (event key)")]
        [Required(ErrorMessage = "Enter the purpose.")]
        [RegularExpression("^[a-z0-9_-]{1,50}$", ErrorMessage = "Use 1-50 lowercase letters, digits, '-' or '_' (e.g. payment).")]
        public string Purpose { get; set; } = "payment";

        [Display(Name = "District")]
        public long? DistrictID { get; set; }

        [Display(Name = "Line")]
        [Required(ErrorMessage = "Enter what the line is for (e.g. Application fee).")]
        [StringLength(200, ErrorMessage = "At most 200 characters.")]
        public string Label { get; set; } = string.Empty;

        /// <summary>Optional name formulas use for this line's amount (fee.&lt;code&gt;).</summary>
        [Display(Name = "Code (optional)")]
        [RegularExpression("^[A-Za-z_][A-Za-z0-9_]{0,49}$", ErrorMessage = "Letters, digits and '_', starting with a letter (e.g. base).")]
        public string? Code { get; set; }

        /// <summary>0 all applications, 1 new applications only, 2 renewals only.</summary>
        [Display(Name = "Charged on")]
        [Range(0, 2, ErrorMessage = "Choose which applications the line is charged on.")]
        public int AppliesTo { get; set; }

        /// <summary>
        /// 1 fixed, 2 rate × number in the form, 3 number in the form, 4 price per answer, 5 slabs, 6 percentage of the
        /// lines above, 7 formula.
        /// </summary>
        [Display(Name = "Amount")]
        [Range(1, 7, ErrorMessage = "Choose how the amount is worked out.")]
        public int Kind { get; set; } = 1;

        [Display(Name = "Applies when (optional)")]
        [StringLength(2000, ErrorMessage = "At most 2000 characters.")]
        public string? AppliesWhen { get; set; }

        [Display(Name = "Formula")]
        [StringLength(4000, ErrorMessage = "At most 4000 characters.")]
        public string? Formula { get; set; }

        /// <summary>Price list / slabs as JSON, filled by the dialog's table editor.</summary>
        public string? TableJson { get; set; }

        /// <summary>The amount / rate / percentage, minimum and maximum taken from the form (a question's path or a formula).</summary>
        [StringLength(2000, ErrorMessage = "At most 2000 characters.")]
        public string? AmountFormula { get; set; }

        [StringLength(2000, ErrorMessage = "At most 2000 characters.")]
        public string? MinFormula { get; set; }

        [StringLength(2000, ErrorMessage = "At most 2000 characters.")]
        public string? MaxFormula { get; set; }

        [Display(Name = "For each row of (optional)")]
        [StringLength(200, ErrorMessage = "At most 200 characters.")]
        [RegularExpression(@"^[A-Za-z0-9_.]+$", ErrorMessage = "A path like data.vehicles (letters, digits, '_' and '.').")]
        public string? RowsPath { get; set; }

        /// <summary>The report form the line reads (its latest save), instead of the application form; empty: the application.</summary>
        [StringLength(100)]
        public string? SourceFormId { get; set; }

        [Display(Name = "Amount (₹)")]
        [Range(typeof(decimal), "0", "99999999", ErrorMessage = "Enter an amount from 0 to 9,99,99,999.")]
        public decimal Amount { get; set; }

        [Display(Name = "Form field")]
        [StringLength(200, ErrorMessage = "At most 200 characters.")]
        [RegularExpression(@"^[A-Za-z0-9_.]+$", ErrorMessage = "A path like data.plotArea (letters, digits, '_' and '.').")]
        public string? FieldPath { get; set; }

        [Display(Name = "Minimum (₹)")]
        [Range(typeof(decimal), "0", "99999999", ErrorMessage = "Enter an amount from 0.")]
        public decimal? MinAmount { get; set; }

        [Display(Name = "Maximum (₹)")]
        [Range(typeof(decimal), "0", "99999999", ErrorMessage = "Enter an amount from 0.")]
        public decimal? MaxAmount { get; set; }

        [Display(Name = "Order")]
        [Range(0, 9999, ErrorMessage = "0 to 9999.")]
        public int SortOrder { get; set; }

        [Display(Name = "Active")]
        public bool IsActive { get; set; } = true;

        [Display(Name = "Can be waived (an officer may waive it for an application, by order)")]
        public bool CanBeWaived { get; set; }
    }

    /// <summary>Fee stage dialog: when the applicant pays which fee.</summary>
    public class PaymentCollectPointFormDto
    {
        public int? Id { get; set; }

        [Required(ErrorMessage = "Choose the service.")]
        public string ServiceCode { get; set; } = string.Empty;

        [Display(Name = "Stage")]
        [Required(ErrorMessage = "Enter the stage.")]
        [RegularExpression(@"^[A-Za-z0-9_.-]{1,100}$", ErrorMessage = "\"submit\", or a step id: letters, digits, '_', '-' or '.'.")]
        public string StageKey { get; set; } = "submit";

        [Display(Name = "Fee (purpose)")]
        [Required(ErrorMessage = "Enter the purpose.")]
        [RegularExpression("^[a-z0-9_-]{1,50}$", ErrorMessage = "Use 1-50 lowercase letters, digits, '-' or '_' (e.g. payment).")]
        public string Purpose { get; set; } = "payment";

        /// <summary>1 pay, then submit; 2 pay and the payment submits.</summary>
        [Display(Name = "How it is collected")]
        [Range(1, 2, ErrorMessage = "Choose how the fee is collected.")]
        public int Mode { get; set; } = 1;

        [Display(Name = "Label shown to the applicant")]
        [StringLength(200, ErrorMessage = "At most 200 characters.")]
        public string? Label { get; set; }

        [Display(Name = "Active")]
        public bool IsActive { get; set; } = true;

        [Display(Name = "Online payment (through the application type's gateway account)")]
        public bool AllowOnline { get; set; } = true;

        [Display(Name = "Offline payment (challan paid at the bank; the applicant uploads the bank receipt; an officer verifies it)")]
        public bool AllowOffline { get; set; }

        [Display(Name = "Printed on the challan")]
        [StringLength(2000, ErrorMessage = "At most 2000 characters.")]
        public string? ChallanDetails { get; set; }

        [Display(Name = "Challan valid for (days)")]
        [Range(1, 365, ErrorMessage = "Between 1 and 365 days.")]
        public int ChallanValidDays { get; set; } = 15;

        [Display(Name = "Never valid past (yearly, MM-dd)")]
        [RegularExpression(@"^\s*(0[1-9]|1[0-2])-(0[1-9]|[12][0-9]|3[01])\s*$", ErrorMessage = "Month-day, e.g. 03-31.")]
        public string? ChallanEndsOn { get; set; }
    }

    /// <summary>
    /// The fee the applicant pays before submitting at the current stage (IPaymentGateService). Inactive when the
    /// stage collects nothing.
    /// </summary>
    public class PaymentGateDto
    {
        public bool Active { get; set; }
        public string? ApplicationId { get; set; }
        public string? ServiceCode { get; set; }
        public string? StageKey { get; set; }
        public string? Purpose { get; set; }

        /// <summary>1 pay, then submit; 2 the payment submits the saved details.</summary>
        public int Mode { get; set; }
        public bool AutoSubmit => Mode == 2;
        public string Label { get; set; } = "Fee";

        /// <summary>The amount, once the application is saved (it may depend on the answers).</summary>
        public decimal? Total { get; set; }
        public bool Paid { get; set; }
        public string? PaidOrderId { get; set; }
        public Guid? PaidTransactionId { get; set; }

        /// <summary>An earlier payment is waiting for the bank's confirmation.</summary>
        public bool AwaitingConfirmation { get; set; }

        /// <summary>Why the fee cannot be paid now (e.g. a number it is worked out from is missing).</summary>
        public string? Reason { get; set; }

        /// <summary>The fee can be paid online (the service has an active gateway account).</summary>
        public bool Online { get; set; }

        /// <summary>The fee may be paid offline: the applicant uploads the bank receipt, an officer verifies it.</summary>
        public bool AllowOffline { get; set; }

        /// <summary>A bank receipt can be uploaded now.</summary>
        public bool CanPayOffline { get; set; }

        /// <summary>The uploaded bank receipt is waiting for an officer; the applicant may submit meanwhile.</summary>
        public bool OfflineAwaiting { get; set; }
        public string? OfflineReceiptNumber { get; set; }

        /// <summary>The latest bank receipt was rejected (nothing newer uploaded): the officer's remarks.</summary>
        public string? OfflineRejectedReason { get; set; }

        /// <summary>
        /// The VLE service fee (CSC wallet), for a VLE only: paid before the fee above and before submitting. Null for
        /// everyone else or when it is turned off (Csc:Enabled).
        /// </summary>
        public CscGateDto? Csc { get; set; }
    }

    /// <summary>The signed-in VLE's service fee of an application, paid from their CSC wallet.</summary>
    public class CscGateDto
    {
        public bool Required { get; set; }
        public bool Paid { get; set; }
        public decimal Amount { get; set; }
        public string Label { get; set; } = "VLE service fee";
        public string? CscId { get; set; }

        /// <summary>CSC's transaction of the payment, once paid.</summary>
        public string? PaidTxn { get; set; }

        /// <summary>An earlier wallet payment is still waiting for CSC's answer.</summary>
        public Guid? PendingPaymentId { get; set; }
    }

    /// <summary>The bank receipt of a fee paid offline (payment-gate.js), relayed to api/payments/offline.</summary>
    public class PaymentOfflineRequestDto
    {
        [Required(ErrorMessage = "Save the application first.")]
        [StringLength(450)]
        public string SubjectId { get; set; } = string.Empty;

        [StringLength(50)]
        public string Purpose { get; set; } = "payment";

        [StringLength(50)]
        public string? ServiceCode { get; set; }

        [StringLength(100)]
        public string? StageKey { get; set; }

        [Required(ErrorMessage = "Generate the challan and pay it at the bank first.")]
        public Guid? ChallanId { get; set; }

        [Required(ErrorMessage = "Enter the bank receipt (BR) number.")]
        [StringLength(100, ErrorMessage = "At most 100 characters.")]
        public string ReceiptNumber { get; set; } = string.Empty;

        [Required(ErrorMessage = "Enter the date on the bank receipt.")]
        public DateTime? PaidOn { get; set; }

        [StringLength(200, ErrorMessage = "At most 200 characters.")]
        public string? Bank { get; set; }

        [Range(0.01, 100000000, ErrorMessage = "Enter the amount on the receipt.")]
        public decimal? Amount { get; set; }

        [Required(ErrorMessage = "Attach the bank receipt.")]
        [StringLength(500)]
        public string ReceiptPath { get; set; } = string.Empty;

        [StringLength(255)]
        public string? ReceiptName { get; set; }
    }

    /// <summary>A choice in a form's drop-down or suggestions (service codes, districts).</summary>
    public class PaymentOptionDto
    {
        public string Value { get; set; } = string.Empty;
        public string Text { get; set; } = string.Empty;
    }

    /// <summary>An application type offered in the gateway account dialog: its form, and the account it already pays into.</summary>
    public class PaymentServiceChoiceDto
    {
        public string Code { get; set; } = string.Empty;
        public string Name { get; set; } = string.Empty;
        public string? FormName { get; set; }

        /// <summary>Another account it pays into (it cannot be ticked here), if any.</summary>
        public string? OtherAccount { get; set; }
    }

    // The Web app's view of /api/payments/* (ATOGRegistration.Payment). Enums travel as numbers:
    //   gateway 1 Easebuzz, 2 Razorpay, 3 BillDesk, 4 State Bank of Sikkim, 10 configured, 20 own code
    //   status  0 created, 1 pending, 2 success, 3 failed, 4 cancelled

    public class PaymentFeeLineDto
    {
        public string Label { get; set; } = string.Empty;
        public decimal Amount { get; set; }
        public string? Detail { get; set; }
        public int? RuleId { get; set; }
        public bool CanBeWaived { get; set; }

        /// <summary>Waived by an officer: what it would have been (Amount is 0), and the order / reason.</summary>
        public decimal? WaivedAmount { get; set; }
        public string? WaiverReason { get; set; }
    }

    public class PaymentQuoteDto
    {
        public string SubjectId { get; set; } = string.Empty;
        public string? SubjectNumber { get; set; }
        public string? Title { get; set; }
        public string ServiceCode { get; set; } = string.Empty;
        public string Purpose { get; set; } = "payment";
        public List<PaymentFeeLineDto> Lines { get; set; } = new();
        public decimal Total { get; set; }
        public string Currency { get; set; } = "INR";
        public string? MerchantName { get; set; }
        public int? Gateway { get; set; }
        public bool CanPay { get; set; }
        public string? Reason { get; set; }
        public PaymentTransactionDto? Paid { get; set; }
        public List<PaymentTransactionDto> Attempts { get; set; } = new();

        /// <summary>The fee stage paying for; with AutoSubmit the successful payment submits the saved details.</summary>
        public string? StageKey { get; set; }
        public bool AutoSubmit { get; set; }

        /// <summary>Offline: allowed, possible now (or why not), the receipt being verified, the last rejected one, the open challan.</summary>
        public bool OfflineAllowed { get; set; }
        public bool CanPayOffline { get; set; }
        public string? OfflineReason { get; set; }
        public PaymentTransactionDto? AwaitingVerification { get; set; }
        public PaymentTransactionDto? LastRejected { get; set; }
        public PaymentChallanDto? Challan { get; set; }
    }

    /// <summary>A challan (pay-in slip) to pay a fee at the bank.</summary>
    public class PaymentChallanDto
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
        public List<PaymentFeeLineDto> Lines { get; set; } = new();
        public string? Details { get; set; }
        public DateTime CreatedOn { get; set; }
        public DateTime ValidUntil { get; set; }
        public bool IsExpired { get; set; }
        public Guid? TransactionId { get; set; }
        public bool IsCancelled { get; set; }
        public string? CancelReason { get; set; }
    }

    /// <summary>A bank receipt on the Bank Receipts desk (IBankReceiptDeskService).</summary>
    public class BankReceiptDeskItemDto
    {
        public Guid TransactionId { get; set; }
        public string SubjectId { get; set; } = string.Empty;
        public string? SubjectNumber { get; set; }

        /// <summary>The form the application was filled in (for the link to it).</summary>
        public string? FormDefinitionId { get; set; }
        public string ServiceCode { get; set; } = string.Empty;
        public string Purpose { get; set; } = string.Empty;
        public string PayerName { get; set; } = string.Empty;
        public decimal Amount { get; set; }
        public string? ChallanNumber { get; set; }
        public string? ReceiptNumber { get; set; }
        public DateTime? PaidOn { get; set; }
        public string? Bank { get; set; }
        public string? ReceiptPath { get; set; }
        public string? ReceiptName { get; set; }

        /// <summary>When the receipt was uploaded (UTC).</summary>
        public DateTime UploadedOn { get; set; }
        public int DaysWaiting { get; set; }

        /// <summary>desk: accept / return here; step: verified with the buttons of <see cref="StepName"/> on the application.</summary>
        public string Mode { get; set; } = "desk";
        public string? StepName { get; set; }
    }

    /// <summary>Accept or return a bank receipt at the desk.</summary>
    public class BankReceiptVerifyDto
    {
        public bool Approve { get; set; }

        [StringLength(500, ErrorMessage = "At most 500 characters.")]
        public string? Remarks { get; set; }
    }

    /// <summary>Generate a challan (Payments/GenerateChallan).</summary>
    public class PaymentChallanRequestDto
    {
        [Required(ErrorMessage = "Save the application first.")]
        [StringLength(450)]
        public string SubjectId { get; set; } = string.Empty;

        [StringLength(50)]
        public string Purpose { get; set; } = "payment";

        [StringLength(100)]
        public string? ServiceCode { get; set; }

        [StringLength(100)]
        public string? StageKey { get; set; }
    }

    public class PaymentCheckoutDto
    {
        public Guid TransactionId { get; set; }
        public string OrderId { get; set; } = string.Empty;
        public decimal Amount { get; set; }

        /// <summary>"redirect", "post" or "razorpay".</summary>
        public string Mode { get; set; } = "redirect";
        public string Url { get; set; } = string.Empty;
        public Dictionary<string, string> Fields { get; set; } = new();
        public string? Options { get; set; }
    }

    public class PaymentTransactionDto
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
        public List<PaymentFeeLineDto> Lines { get; set; } = new();
        public int Gateway { get; set; }
        public int Environment { get; set; }
        public int Status { get; set; }
        public string? GatewayPaymentId { get; set; }
        public string? BankReference { get; set; }
        public string? PaymentMode { get; set; }
        public string? StatusMessage { get; set; }
        public DateTime CreatedOn { get; set; }
        public DateTime? CompletedOn { get; set; }

        /// <summary>Paid offline: the challan and the date on the bank receipt.</summary>
        public bool IsOffline { get; set; }
        public string? ChallanNumber { get; set; }
        public DateTime? OfflinePaidOn { get; set; }

        /// <summary>The page the payer came from (offered after the result).</summary>
        public string? ContinueUrl { get; set; }

        /// <summary>Paid at a fee stage that submits the saved details once paid.</summary>
        public bool AutoSubmit { get; set; }
    }

    /// <summary>The "Pay now" form (Payments/Pay → Payments/Start).</summary>
    public class PaymentStartFormDto
    {
        [Required, StringLength(100)]
        public string ApplicationId { get; set; } = string.Empty;

        [StringLength(50)]
        public string? Purpose { get; set; }

        [StringLength(100)]
        public string? ServiceCode { get; set; }

        [StringLength(500)]
        public string? ReturnTo { get; set; }

        /// <summary>The fee stage paying for (see PaymentGateDto.StageKey).</summary>
        [StringLength(100)]
        [RegularExpression(@"^[A-Za-z0-9_.-]{1,100}$")]
        public string? Stage { get; set; }
    }

    /// <summary>Sent by the Web app to start paying (it knows the payer's browser and its own address).</summary>
    public class PaymentInitiateDto
    {
        public string SubjectId { get; set; } = string.Empty;
        public string Purpose { get; set; } = "payment";
        public string? ServiceCode { get; set; }
        public string? ContinueUrl { get; set; }
        public string? StageKey { get; set; }
        public string ReturnUrl { get; set; } = string.Empty;
        public string? ClientIp { get; set; }
        public string? UserAgent { get; set; }
    }

    /// <summary>What a gateway posted to the payer's browser, relayed to the API.</summary>
    public class PaymentGatewayMessageDto
    {
        public Dictionary<string, string> Fields { get; set; } = new();
    }
}
