using ATOGRegistration.Application.DTOs;
using ATOGRegistration.Shared.Models;

namespace ATOGRegistration.Application.Interfaces
{
    /// <summary>
    /// Bank Receipts: the bank receipts (fees paid offline against a challan) an officer may verify now. A receipt is
    /// listed when its application waits at a Wait for Event step for the fee whose receipt verifiers include the officer
    /// (accepted or returned here), or at an officer step that verifies offline payments the officer can act on (verified
    /// there with the step's buttons; listed with a link). Other receipts are verified in Payments → Transactions.
    /// </summary>
    public interface IBankReceiptDeskService
    {
        Task<IReadOnlyList<BankReceiptDeskItemDto>> ListAsync(string userId, CancellationToken cancellationToken = default);

        /// <summary>
        /// Accepts (the fee is paid; the application moves on) or returns (remarks required; the applicant is told and
        /// uploads another against the same challan) a receipt the officer may verify at the desk.
        /// </summary>
        Task<Result> VerifyAsync(Guid transactionId, bool approve, string? remarks, string userId, CancellationToken cancellationToken = default);
    }
}
