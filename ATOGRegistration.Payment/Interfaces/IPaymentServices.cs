using ATOGRegistration.Payment.Models.Dtos;
using ATOGRegistration.Payment.Models.Enums;

namespace ATOGRegistration.Payment.Interfaces
{
    /// <summary>Paying for an application: quote, start, gateway returns/webhooks, status.</summary>
    public interface IPaymentService
    {
        /// <summary>
        /// The fee for the record and purpose, and whether this user can pay it now. <paramref name="serviceCode"/>:
        /// the service named by the paying page (null: the host works it out). <paramref name="stageKey"/>: the fee stage
        /// paying for (the quote then says whether a successful payment submits the saved details).
        /// </summary>
        Task<PaymentResult<FeeQuoteDto>> GetQuoteAsync(string subjectId, string purpose, string userId, string? serviceCode = null, string? stageKey = null, CancellationToken cancellationToken = default);

        /// <summary>The active fee stage of a service, or null when the stage collects nothing.</summary>
        Task<CollectPointDto?> GetCollectPointAsync(string serviceCode, string stageKey, CancellationToken cancellationToken = default);

        /// <summary>Creates a transaction and the gateway order; returns how the browser continues to the gateway.</summary>
        Task<PaymentResult<CheckoutDto>> InitiateAsync(InitiatePaymentRequest request, string userId, CancellationToken cancellationToken = default);

        /// <summary>
        /// The payer came back from the gateway. The message is verified (hash/signature) and, when in doubt, the
        /// status is asked from the gateway. Never trusts the browser.
        /// </summary>
        Task<PaymentResult<TransactionDto>> HandleReturnAsync(Guid transactionId, GatewayMessage message, CancellationToken cancellationToken = default);

        /// <summary>A server-to-server notification from the gateway.</summary>
        Task<PaymentResult> HandleWebhookAsync(PayGateway gateway, string serviceCode, GatewayMessage message, CancellationToken cancellationToken = default);

        /// <summary>Asks the gateway for the current status of an unfinished transaction.</summary>
        Task<PaymentResult<TransactionDto>> RefreshStatusAsync(Guid transactionId, CancellationToken cancellationToken = default);

        /// <summary>A transaction the user may see (their own, or any with <paramref name="isAdmin"/>).</summary>
        Task<PaymentResult<TransactionDto>> GetTransactionAsync(Guid transactionId, string userId, bool isAdmin, CancellationToken cancellationToken = default);

        Task<IReadOnlyList<TransactionDto>> GetForSubjectAsync(string subjectId, CancellationToken cancellationToken = default);

        /// <summary>Where the unpaid fees of several records stand (lists); records with nothing to say are left out.</summary>
        Task<IReadOnlyDictionary<string, SubjectPaymentStateDto>> GetPaymentStatesAsync(IReadOnlyCollection<string> subjectIds, CancellationToken cancellationToken = default);

        /// <summary>
        /// Waives fee lines that can be waived (or takes waivers back) for a record whose fee is not paid and has no bank
        /// receipt awaiting verification; returns the fee as it is now. A challan for the old amount is cancelled. Whether
        /// the user may waive is for the caller to decide (e.g. a workflow button).
        /// </summary>
        Task<PaymentResult<FeeQuoteDto>> WaiveAsync(WaiveFeeRequest request, string userId, CancellationToken cancellationToken = default);

        /// <summary>
        /// A record's fee for assessing: as it is now (assessed, or each fee line as an item), whether it can be assessed
        /// now, and its assessments.
        /// </summary>
        Task<PaymentResult<FeeAssessmentDto>> GetAssessmentAsync(string subjectId, string purpose, string userId, string? serviceCode = null, CancellationToken cancellationToken = default);

        /// <summary>
        /// Assesses a record's fee (or takes it back to its fee lines) while it is not paid and has no bank receipt
        /// awaiting verification; the newest assessment fixes the fee. What may change is the caller's to say
        /// (SaveFeeAssessmentRequest.Allowed, e.g. from the workflow step); a challan for the old amount is cancelled.
        /// </summary>
        Task<PaymentResult<FeeAssessmentDto>> SaveAssessmentAsync(SaveFeeAssessmentRequest request, string userId, CancellationToken cancellationToken = default);

        /// <summary>The fees (purposes) of a record that were assessed at least once.</summary>
        Task<IReadOnlyList<string>> GetAssessedPurposesAsync(string subjectId, CancellationToken cancellationToken = default);

        /// <summary>The record's fee was assessed (at the step named, when given).</summary>
        Task<bool> IsAssessedAsync(string subjectId, string purpose, string? stepName = null, CancellationToken cancellationToken = default);

        /// <summary>The waivers of a record (taken back ones too), newest first.</summary>
        Task<IReadOnlyList<FeeWaiverDto>> GetWaiversAsync(string subjectId, CancellationToken cancellationToken = default);

        /// <summary>
        /// A payment (order id, gateway payment id or an accepted bank receipt number) or a challan by its reference, for
        /// the public verification page; null when there is none.
        /// </summary>
        Task<PaymentProofDto?> FindProofAsync(string reference, CancellationToken cancellationToken = default);

        /// <summary>Bank receipts awaiting verification, oldest first (for the bank receipts desk; the host decides who sees which).</summary>
        Task<IReadOnlyList<TransactionDto>> GetAwaitingVerificationAsync(int take = 500, CancellationToken cancellationToken = default);

        /// <summary>
        /// The payer uploaded a bank receipt for the full fee of a fee stage that accepts offline payment. Recorded as an
        /// offline payment awaiting verification; it does not count as paid until an officer accepts it. One at a time.
        /// </summary>
        Task<PaymentResult<TransactionDto>> SubmitOfflineAsync(SubmitOfflinePaymentRequest request, string userId, CancellationToken cancellationToken = default);

        /// <summary>
        /// Accepts (Success: the fee is paid and the host is told, as for an online payment) or rejects (remarks
        /// required; the payer may upload another) a receipt awaiting verification. Whether the user may verify is for
        /// the caller to decide (a workflow step, or the payment register's permission).
        /// </summary>
        /// <summary>
        /// Records a payment the service's own code took (its own gateway page or SDK, a CSC wallet…), by its own payment
        /// code (OrderId). Sent again it updates the same payment (pending → success, failed…); a success is final. A
        /// success counts like any payment here: the fee is settled, receipts and reports show it, and the host is told
        /// (the workflow's Wait for Event for the purpose moves on, "pay &amp; submit" submits, a licence recorded on
        /// payment is issued).
        /// </summary>
        Task<PaymentResult<TransactionDto>> RecordExternalAsync(RecordExternalPaymentRequest request, string actorId, CancellationToken cancellationToken = default);

        Task<PaymentResult<TransactionDto>> VerifyOfflineAsync(VerifyOfflinePaymentRequest request, string verifierId, CancellationToken cancellationToken = default);

        /// <summary>
        /// The challan for paying the fee offline: the payer's challan still valid for the same amount, otherwise a new
        /// one (number, amount and fee lines fixed, the fee stage's bank details, valid for the stage's days).
        /// </summary>
        Task<PaymentResult<ChallanDto>> GenerateChallanAsync(GenerateChallanRequest request, string userId, CancellationToken cancellationToken = default);

        /// <summary>A challan the user may see (their own, or any with <paramref name="isAdmin"/>).</summary>
        Task<PaymentResult<ChallanDto>> GetChallanAsync(Guid challanId, string userId, bool isAdmin, CancellationToken cancellationToken = default);

        /// <summary>
        /// Purposes (event keys) the service can be paid for: its active fee lines, when it has an active merchant account
        /// (and a fee stage collecting the purpose takes online payment, if any does), or a fee stage takes it offline.
        /// </summary>
        Task<IReadOnlySet<string>> GetPayablePurposesAsync(string serviceCode, CancellationToken cancellationToken = default);
    }

    /// <summary>Merchant accounts, fee lines and the transaction register.</summary>
    public interface IPaymentAdminService
    {
        Task<IReadOnlyList<MerchantDto>> ListMerchantsAsync(CancellationToken cancellationToken = default);

        /// <summary>The standard URLs of every gateway and mode (used where an account leaves its own empty).</summary>
        IReadOnlyList<GatewayUrlsDto> GatewayUrlDefaults();
        Task<PaymentResult<MerchantDto>> SaveMerchantAsync(int? id, SaveMerchantRequest request, string userId, CancellationToken cancellationToken = default);
        Task<PaymentResult> DeleteMerchantAsync(int id, CancellationToken cancellationToken = default);

        /// <summary>The form questions holding the payer's name, email and mobile for an application type.</summary>
        Task<PayerFieldsDto> GetPayerFieldsAsync(string serviceCode, CancellationToken cancellationToken = default);
        Task<PaymentResult<PayerFieldsDto>> SavePayerFieldsAsync(PayerFieldsDto request, string userId, CancellationToken cancellationToken = default);

        Task<IReadOnlyList<FeeRuleDto>> ListFeeRulesAsync(string? serviceCode, CancellationToken cancellationToken = default);
        Task<PaymentResult<FeeRuleDto>> SaveFeeRuleAsync(int? id, SaveFeeRuleRequest request, string userId, CancellationToken cancellationToken = default);
        Task<PaymentResult> DeleteFeeRuleAsync(int id, CancellationToken cancellationToken = default);
        /// <summary>Fee stages: when the applicant pays which fee (all services when <paramref name="serviceCode"/> is null).</summary>
        Task<IReadOnlyList<CollectPointDto>> ListCollectPointsAsync(string? serviceCode, CancellationToken cancellationToken = default);
        Task<PaymentResult<CollectPointDto>> SaveCollectPointAsync(int? id, SaveCollectPointRequest request, string userId, CancellationToken cancellationToken = default);
        Task<PaymentResult> DeleteCollectPointAsync(int id, CancellationToken cancellationToken = default);

        /// <summary>Works out the fee from saved lines and sample form data, without a real application.</summary>
        Task<PaymentResult<FeeQuoteDto>> PreviewFeeAsync(FeePreviewRequest request, CancellationToken cancellationToken = default);

        Task<TransactionPage> ListTransactionsAsync(TransactionQuery query, CancellationToken cancellationToken = default);

        /// <summary>
        /// Collections by service, fee and fee line over a period: successful payments split online / at the bank, and
        /// the charges waived on them (from each payment's own fee lines, so later changes of the lines do not alter it).
        /// </summary>
        Task<CollectionsReportDto> GetCollectionsAsync(CollectionsQuery query, CancellationToken cancellationToken = default);

        /// <summary>Tells the host again about a successful payment it has not accepted yet.</summary>
        Task<PaymentResult> RetryNotifyAsync(Guid transactionId, CancellationToken cancellationToken = default);
    }
}
