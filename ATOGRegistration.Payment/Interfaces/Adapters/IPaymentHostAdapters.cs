using ATOGRegistration.Payment.Models.Dtos;

namespace ATOGRegistration.Payment.Interfaces.Adapters
{
    /// <summary>Implemented by the host: the records being paid for and the people paying.</summary>
    public interface IPaymentSubjectProvider
    {
        /// <summary>
        /// The record being paid for. <paramref name="serviceCode"/> is given when the page paying for it names the
        /// service (merchant account and fee) itself; otherwise the host works it out (e.g. from the record's workflow).
        /// </summary>
        Task<PaymentSubject?> GetSubjectAsync(string subjectId, string? serviceCode, CancellationToken cancellationToken = default);

        Task<PaymentPayer?> GetPayerAsync(string userId, CancellationToken cancellationToken = default);

        /// <summary>
        /// Null when the user may pay this purpose for the record now, otherwise why not. Paying does not need a
        /// workflow: hosts decide (e.g. who may see the record).
        /// </summary>
        Task<string?> CheckCanPayAsync(string subjectId, string purpose, string userId, CancellationToken cancellationToken = default);
    }

    /// <summary>
    /// Implemented by the host: a payment succeeded (e.g. signal the workflow's Wait for Event step). Called once per
    /// transaction; an exception leaves it unnotified and it is retried in the background, so it must be idempotent.
    /// </summary>
    public interface IPaymentSucceededHandler
    {
        Task OnPaymentSucceededAsync(PaymentSucceeded payment, CancellationToken cancellationToken = default);
    }

    /// <summary>
    /// Implemented by the host (optional): an officer rejected a bank receipt; tell the payer why and that a valid one
    /// is to be uploaded. A failure is logged; the rejection stands.
    /// </summary>
    public interface IOfflineReceiptRejectedHandler
    {
        Task OnReceiptRejectedAsync(OfflineReceiptRejected rejection, CancellationToken cancellationToken = default);
    }
}
