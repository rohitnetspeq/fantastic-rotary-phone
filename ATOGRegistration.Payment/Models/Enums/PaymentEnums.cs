namespace ATOGRegistration.Payment.Models.Enums
{
    public enum PayGateway : byte
    {
        Easebuzz = 1,
        Razorpay = 2,
        BillDesk = 3,

        /// <summary>State Bank of Sikkim (SBSePAY): pipe string with a salted SHA-256 checksum, no webhooks (SbsGateway).</summary>
        Sbs = 4,

        /// <summary>
        /// Any gateway with an HTTP API, described on its account (utblPayMerchant.ApiConfigJson) instead of code, e.g. a
        /// state bank's own API without webhooks or a salt (ConfiguredGateway).
        /// </summary>
        Configured = 10,

        /// <summary>
        /// Paid through the service's own code (its own gateway page or SDK, a CSC wallet…) and recorded here
        /// (RecordExternalAsync, utblPayTransaction.ExternalProvider), so fees, receipts and the workflow see it.
        /// </summary>
        External = 20
    }

    /// <summary>Which of the gateway's environments a merchant account talks to.</summary>
    public enum PayEnvironment : byte
    {
        Test = 0,
        Live = 1
    }

    public enum PayStatus : byte
    {
        /// <summary>Created here; the payer has not reached the gateway yet.</summary>
        Created = 0,

        /// <summary>The gateway has the order, or reported the payment as pending (e.g. awaiting bank confirmation).</summary>
        Pending = 1,

        Success = 2,
        Failed = 3,

        /// <summary>The payer closed the gateway page, or the order expired without a payment.</summary>
        Cancelled = 4,

        /// <summary>Paid offline (bank receipt uploaded): an officer has not verified it yet. Does not count as paid.</summary>
        AwaitingVerification = 5,

        /// <summary>An offline payment the officer did not accept (remarks in StatusMessage); the payer may upload another.</summary>
        Rejected = 6
    }

    public enum FeeRuleKind : byte
    {
        /// <summary>A fixed amount.</summary>
        Fixed = 1,

        /// <summary>Rate × a number read from the form data (e.g. area × rate per sq ft).</summary>
        PerUnit = 2,

        /// <summary>The amount is a number read from the form data.</summary>
        FromField = 3,

        /// <summary>
        /// A price per answer of a form field (e.g. category Hotel ₹5,000, Resort ₹10,000); a multiple-choice answer
        /// adds up the prices of the chosen items.
        /// </summary>
        PriceList = 4,

        /// <summary>A number in the form falls in a slab (e.g. up to 10 rooms ₹1,000); a slab may charge per unit.</summary>
        Slabs = 5,

        /// <summary>A percentage of the lines above it (e.g. 10% surcharge, 18% GST), or of a formula.</summary>
        Percent = 6,

        /// <summary>The amount is a formula over the form's answers and other values (see FeeExpression).</summary>
        Formula = 7
    }

    /// <summary>Which applications a fee line is charged on.</summary>
    public enum FeeAppliesTo : byte
    {
        All = 0,

        /// <summary>Only new applications (not renewals of a licence).</summary>
        NewOnly = 1,

        /// <summary>Only renewals (set on the Licences page: renewal fee, late fine, …).</summary>
        RenewalOnly = 2
    }

    /// <summary>How a fee stage collects its fee from the applicant.</summary>
    public enum PayCollectMode : byte
    {
        /// <summary>The applicant pays first, then submits as usual; submitting is refused while the fee is unpaid.</summary>
        PayThenSubmit = 1,

        /// <summary>The details are saved, the applicant pays, and the successful payment submits them.</summary>
        AutoSubmit = 2
    }

    /// <summary>Where a gateway message came from.</summary>
    public enum PayCallbackSource : byte
    {
        Return = 1,
        Webhook = 2,
        StatusCheck = 3
    }
}
